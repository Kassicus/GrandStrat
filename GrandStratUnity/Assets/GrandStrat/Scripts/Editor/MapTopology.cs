using System;
using System.Collections.Generic;
using GrandStrat.Geometry;
using GrandStrat.Map;
using UnityEngine;

namespace GrandStrat.EditorTools
{
    public sealed class TopologyOptions
    {
        /// <summary>
        /// The furthest a simplified boundary may stray from the source, in map units (degrees at the
        /// equator). Zero keeps every source point.
        /// </summary>
        public double simplifyTolerance = 0.01;

        /// <summary>
        /// Islands and lakes smaller than this many square kilometres are left out. A province always
        /// keeps its largest piece, however small.
        /// </summary>
        public double minIsletKm2 = 25;

        /// <summary>
        /// An island is only left out if it is also smaller than this share of its province's largest
        /// piece. That keeps the atolls of a province that is nothing but small islands.
        /// </summary>
        public double minIsletShare = 0.05;

        /// <summary>How many rounds of putting detail back are allowed when simplifying makes boundaries cross.</summary>
        public int maxRepairPasses = 12;
    }

    public sealed class TopologyReport
    {
        public int sourceRings;
        public int sourcePoints;
        public int edgesWithExtraOwners;

        public int droppedIslets;
        public int droppedLakes;
        public int orphanHoles;
        public int brokenRings;
        public int arcMismatches;

        public int arcs;
        public int coastArcs;
        public int borderArcs;
        public int seamArcs;
        public int arcPoints;
        public int rings;
        public int polygons;
        public int points;
        public int triangles;

        public int repairPasses;
        public int relaxedArcs;
        public int remainingCrossings;
        public int untriangulatedPolygons;
        public double maxTriangulationDeviation;
    }

    /// <summary>
    /// Turns a pile of polygons that happen to share edges into a real topology.
    ///
    /// Source shapes ("units") are added ring by ring. Units are then merged into groups, and
    /// <see cref="Dissolve"/> works out each group's outline, cuts every outline into arcs at the
    /// points where three or more groups meet, simplifies each arc once so neighbours still fit
    /// together exactly, and triangulates the result.
    /// </summary>
    public sealed class MapTopology
    {
        const double EarthRadiusKm = 6371.0088;
        const double Deg2Rad = Math.PI / 180.0;
        const double Rad2Deg = 180.0 / Math.PI;

        /// <summary>
        /// Hashes the packed pairs used as keys here. The built-in hash of a long folds its two halves
        /// together, and since most edges join consecutively numbered vertices that would put hundreds
        /// of thousands of them on the same few values, turning every lookup into a long walk.
        /// </summary>
        sealed class PairComparer : IEqualityComparer<long>
        {
            public bool Equals(long a, long b)
            {
                return a == b;
            }

            public int GetHashCode(long key)
            {
                return (int)(((ulong)key * 0x9E3779B97F4A7C15UL) >> 32);
            }
        }

        struct EdgeOwners
        {
            public int first;
            public int second; // -1 when only one unit has the edge
        }

        struct BoundaryEdge
        {
            public int from;
            public int to;
            public int right; // the group on the other side, or -1
        }

        sealed class TracedRing
        {
            public int[] vertices;
            public int[] rights;      // for each vertex, the group to the right of the edge that leaves it
            public double signedArea; // in the longitude/latitude plane; positive for an outer ring
            public double areaKm2;
            public bool pureCoast;
            public readonly List<int> arcRefs = new List<int>();
        }

        sealed class ArcBuild
        {
            public int[] vertices;
            public int left;
            public int right;
            public bool seam;
            public double tolerance;
            public int[] kept;
        }

        readonly List<double> xs = new List<double>(1 << 16);
        readonly List<double> ys = new List<double>(1 << 16);
        readonly Dictionary<(double, double), int> vertexIds = new Dictionary<(double, double), int>(1 << 16);
        readonly List<List<int[]>> unitRings = new List<List<int[]>>();
        Dictionary<long, EdgeOwners> edges;
        double[] projectedY;

        public int UnitCount => unitRings.Count;
        public int VertexCount => xs.Count;
        public int SourceRingCount { get; private set; }
        public int SourcePointCount { get; private set; }
        public int EdgesWithExtraOwners { get; private set; }

        public int AddUnit()
        {
            unitRings.Add(new List<int[]>());
            edges = null;
            return unitRings.Count - 1;
        }

        /// <summary>
        /// Adds a ring to a unit and returns its area on the sphere in square kilometres, or 0 when the
        /// ring is degenerate and was left out.
        /// </summary>
        /// <param name="lonLat">Longitude and latitude of each point in turn. A repeated closing point is fine.</param>
        public double AddRing(int unit, IReadOnlyList<double> lonLat, bool isHole)
        {
            var ring = new List<int>(lonLat.Count / 2);
            for (int i = 0; i + 1 < lonLat.Count; i += 2)
            {
                int id = Vertex(lonLat[i], lonLat[i + 1]);
                if (ring.Count == 0 || ring[ring.Count - 1] != id) ring.Add(id);
            }

            if (ring.Count > 1 && ring[0] == ring[ring.Count - 1]) ring.RemoveAt(ring.Count - 1);
            if (ring.Count < 3) return 0;

            // The unit's land is kept on the left of every ring: outer rings run counter-clockwise, holes clockwise.
            int[] vertices = ring.ToArray();
            if ((SignedArea(vertices) > 0) == isHole) Array.Reverse(vertices);

            unitRings[unit].Add(vertices);
            SourceRingCount++;
            SourcePointCount += vertices.Length;
            edges = null;
            return SphericalArea(vertices);
        }

        /// <summary>Whether a unit's shape, as it was added, contains a (longitude, latitude) point.</summary>
        public bool UnitContains(int unit, double lon, double lat)
        {
            // Even-odd across all of the unit's rings, so a point in a hole counts as outside.
            bool inside = false;
            foreach (int[] ring in unitRings[unit])
            {
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i, i++)
                {
                    double ax = xs[ring[i]], ay = ys[ring[i]];
                    double bx = xs[ring[j]], by = ys[ring[j]];
                    if ((ay > lat) != (by > lat) && lon < (bx - ax) * (lat - ay) / (by - ay) + ax) inside = !inside;
                }
            }

            return inside;
        }

        int Vertex(double lon, double lat)
        {
            if (!vertexIds.TryGetValue((lon, lat), out int id))
            {
                id = xs.Count;
                xs.Add(lon);
                ys.Add(lat);
                vertexIds.Add((lon, lat), id);
            }

            return id;
        }

        static long Key(int a, int b)
        {
            return a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        }

        void EnsureEdges()
        {
            if (edges != null) return;

            edges = new Dictionary<long, EdgeOwners>(SourcePointCount, new PairComparer());
            EdgesWithExtraOwners = 0;
            for (int unit = 0; unit < unitRings.Count; unit++)
            {
                foreach (int[] ring in unitRings[unit])
                {
                    for (int i = 0; i < ring.Length; i++)
                    {
                        long key = Key(ring[i], ring[(i + 1) % ring.Length]);
                        if (!edges.TryGetValue(key, out EdgeOwners owners))
                        {
                            edges.Add(key, new EdgeOwners { first = unit, second = -1 });
                        }
                        else if (owners.second < 0 && owners.first != unit)
                        {
                            owners.second = unit;
                            edges[key] = owners;
                        }
                        else
                        {
                            EdgesWithExtraOwners++;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// The length of border each pair of touching units shares, in degrees. Keys pack the two unit
        /// indices: the smaller in the high 32 bits, the larger in the low.
        /// </summary>
        public Dictionary<long, double> UnitBorderLengths()
        {
            EnsureEdges();
            var result = new Dictionary<long, double>(new PairComparer());
            foreach (KeyValuePair<long, EdgeOwners> edge in edges)
            {
                if (edge.Value.second < 0) continue;

                int a = (int)(edge.Key >> 32);
                int b = (int)(edge.Key & 0xFFFFFFFF);
                double dx = xs[a] - xs[b];
                double dy = ys[a] - ys[b];
                long pair = Key(edge.Value.first, edge.Value.second);
                result.TryGetValue(pair, out double length);
                result[pair] = length + Math.Sqrt(dx * dx + dy * dy);
            }

            return result;
        }

        // ---- Dissolve -------------------------------------------------------------------------------

        /// <summary>
        /// Builds the shapes of the groups the units were merged into.
        /// </summary>
        /// <param name="groupOfUnit">The group each unit belongs to, or -1 to leave the unit out.</param>
        public MapGeometry Dissolve(IReadOnlyList<int> groupOfUnit, int groupCount, TopologyOptions options, TopologyReport report)
        {
            if (groupOfUnit.Count != unitRings.Count) throw new ArgumentException("One group is needed per unit.", nameof(groupOfUnit));
            options ??= new TopologyOptions();
            report ??= new TopologyReport();

            EnsureEdges();
            report.sourceRings = SourceRingCount;
            report.sourcePoints = SourcePointCount;
            report.edgesWithExtraOwners = EdgesWithExtraOwners;

            // 1. Each group's outline: the unit edges that have a different group, or nothing, on the far side.
            var boundary = new List<BoundaryEdge>[groupCount];
            for (int g = 0; g < groupCount; g++) boundary[g] = new List<BoundaryEdge>();

            for (int unit = 0; unit < unitRings.Count; unit++)
            {
                int group = groupOfUnit[unit];
                if (group < 0) continue;

                foreach (int[] ring in unitRings[unit])
                {
                    for (int i = 0; i < ring.Length; i++)
                    {
                        int from = ring[i];
                        int to = ring[(i + 1) % ring.Length];
                        EdgeOwners owners = edges[Key(from, to)];
                        int otherUnit = owners.first == unit ? owners.second : owners.first;
                        int otherGroup = otherUnit >= 0 ? groupOfUnit[otherUnit] : -1;
                        if (otherGroup == group) continue; // inside the group
                        boundary[group].Add(new BoundaryEdge { from = from, to = to, right = otherGroup });
                    }
                }
            }

            // 2. Join the edges into rings, drop specks, and sort the rings into polygons.
            var polygonsByGroup = new List<List<TracedRing>>[groupCount];
            for (int g = 0; g < groupCount; g++)
            {
                List<TracedRing> rings = Trace(boundary[g], report);
                boundary[g] = null;
                polygonsByGroup[g] = BuildPolygons(rings, options, report);
            }

            // 3. Cut the rings into arcs wherever the pair of groups either side changes.
            var degree = new int[xs.Count];
            var seen = new HashSet<long>(new PairComparer());
            foreach (List<List<TracedRing>> polygons in polygonsByGroup)
            {
                foreach (List<TracedRing> polygon in polygons)
                {
                    foreach (TracedRing ring in polygon)
                    {
                        for (int i = 0; i < ring.vertices.Length; i++)
                        {
                            int a = ring.vertices[i];
                            int b = ring.vertices[(i + 1) % ring.vertices.Length];
                            if (!seen.Add(Key(a, b))) continue;
                            degree[a]++;
                            degree[b]++;
                        }
                    }
                }
            }

            seen = null;
            var arcs = new List<ArcBuild>();
            var arcOfEdge = new Dictionary<long, int>(new PairComparer());
            for (int g = 0; g < groupCount; g++)
            {
                foreach (List<TracedRing> polygon in polygonsByGroup[g])
                {
                    foreach (TracedRing ring in polygon) CutIntoArcs(ring, g, degree, arcs, arcOfEdge, options, report);
                }
            }

            arcOfEdge = null;

            // 4. Simplify each arc once, then put detail back wherever that broke something.
            EnsureProjected();
            foreach (ArcBuild arc in arcs) arc.kept = Simplify(arc);
            Repair(arcs, polygonsByGroup, options, report);

            // 5. Write it all out.
            MapGeometry geometry = Emit(arcs, polygonsByGroup, groupCount, report);
            Triangulate(geometry, report);
            return geometry;
        }

        List<TracedRing> Trace(List<BoundaryEdge> list, TopologyReport report)
        {
            var rings = new List<TracedRing>();
            int count = list.Count;
            if (count == 0) return rings;

            // Edges leaving each vertex, as linked lists threaded through nextFromSame.
            var firstFrom = new Dictionary<int, int>(count);
            var nextFromSame = new int[count];
            for (int i = count - 1; i >= 0; i--)
            {
                nextFromSame[i] = firstFrom.TryGetValue(list[i].from, out int head) ? head : -1;
                firstFrom[list[i].from] = i;
            }

            var used = new bool[count];
            var vertices = new List<int>();
            var rights = new List<int>();

            for (int start = 0; start < count; start++)
            {
                if (used[start]) continue;

                vertices.Clear();
                rights.Clear();
                int current = start;
                bool closed = false;
                while (true)
                {
                    used[current] = true;
                    vertices.Add(list[current].from);
                    rights.Add(list[current].right);

                    // Where two parts of the group touch at a point there is a choice of ways on. Turning
                    // as far left as possible keeps to the same part, so rings never cross themselves.
                    int at = list[current].to;
                    int best = -1;
                    double bestTurn = double.NegativeInfinity;
                    int candidate = firstFrom.TryGetValue(at, out int first) ? first : -1;
                    for (; candidate >= 0; candidate = nextFromSame[candidate])
                    {
                        if (used[candidate] && candidate != start) continue;
                        double turn = Turn(list[current].from, at, list[candidate].to);
                        if (turn > bestTurn)
                        {
                            bestTurn = turn;
                            best = candidate;
                        }
                    }

                    if (best < 0) break;
                    if (best == start)
                    {
                        closed = true;
                        break;
                    }

                    current = best;
                }

                if (!closed || vertices.Count < 3)
                {
                    report.brokenRings++;
                    continue;
                }

                var ring = new TracedRing { vertices = vertices.ToArray(), rights = rights.ToArray(), pureCoast = true };
                foreach (int right in ring.rights)
                {
                    if (right >= 0) ring.pureCoast = false;
                }

                ring.signedArea = SignedArea(ring.vertices);
                ring.areaKm2 = SphericalArea(ring.vertices);
                rings.Add(ring);
            }

            return rings;
        }

        /// <summary>How far left (positive) or right (negative) the path a → b → c turns at b, in radians.</summary>
        double Turn(int a, int b, int c)
        {
            double inX = xs[b] - xs[a];
            double inY = ys[b] - ys[a];
            double outX = xs[c] - xs[b];
            double outY = ys[c] - ys[b];
            return Math.Atan2(inX * outY - inY * outX, inX * outX + inY * outY);
        }

        List<List<TracedRing>> BuildPolygons(List<TracedRing> rings, TopologyOptions options, TopologyReport report)
        {
            var outers = new List<TracedRing>();
            var holes = new List<TracedRing>();
            foreach (TracedRing ring in rings)
            {
                if (ring.signedArea > 0) outers.Add(ring);
                else holes.Add(ring);
            }

            outers.Sort((a, b) => b.areaKm2.CompareTo(a.areaKm2));

            // The largest piece always stays, so no province disappears altogether, and so does
            // anything that is not small beside it.
            double isletLimit = outers.Count > 0 ? Math.Min(options.minIsletKm2, outers[0].areaKm2 * options.minIsletShare) : 0;

            var polygons = new List<List<TracedRing>>();
            for (int i = 0; i < outers.Count; i++)
            {
                if (i > 0 && outers[i].pureCoast && outers[i].areaKm2 < isletLimit)
                {
                    report.droppedIslets++;
                    continue;
                }

                polygons.Add(new List<TracedRing> { outers[i] });
            }

            foreach (TracedRing hole in holes)
            {
                if (hole.pureCoast && hole.areaKm2 < options.minIsletKm2)
                {
                    report.droppedLakes++;
                    continue;
                }

                // A hole belongs to the smallest outer ring around it. The middle of one of its edges
                // is a safe point to test: it can't lie on the outer ring.
                double x = (xs[hole.vertices[0]] + xs[hole.vertices[1]]) * 0.5;
                double y = (ys[hole.vertices[0]] + ys[hole.vertices[1]]) * 0.5;
                List<TracedRing> owner = null;
                for (int i = polygons.Count - 1; i >= 0; i--)
                {
                    if (Contains(polygons[i][0].vertices, x, y))
                    {
                        owner = polygons[i];
                        break;
                    }
                }

                if (owner == null)
                {
                    report.orphanHoles++;
                    continue;
                }

                owner.Add(hole);
            }

            return polygons;
        }

        bool Contains(int[] ring, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i, i++)
            {
                double ax = xs[ring[i]], ay = ys[ring[i]];
                double bx = xs[ring[j]], by = ys[ring[j]];
                if ((ay > y) != (by > y) && x < (bx - ax) * (y - ay) / (by - ay) + ax) inside = !inside;
            }

            return inside;
        }

        /// <summary>
        /// An edge that exists only because the source cut a shape at the antimeridian or closed it
        /// along the pole. Drawing it would put a line across the map's wrap seam.
        /// </summary>
        bool IsSeam(int a, int b)
        {
            const double edgeOfMap = 179.999;
            const double pole = -89.9;
            return (Math.Abs(xs[a]) >= edgeOfMap && Math.Abs(xs[b]) >= edgeOfMap) || (ys[a] <= pole && ys[b] <= pole);
        }

        void CutIntoArcs(
            TracedRing ring, int group, int[] degree, List<ArcBuild> arcs, Dictionary<long, int> arcOfEdge,
            TopologyOptions options, TopologyReport report)
        {
            int[] vertices = ring.vertices;
            int n = vertices.Length;

            // What lies across each edge: another group, open water (-1), or a seam (-2).
            var across = new int[n];
            for (int i = 0; i < n; i++)
            {
                across[i] = ring.rights[i] >= 0 ? ring.rights[i] : IsSeam(vertices[i], vertices[(i + 1) % n]) ? -2 : -1;
            }

            // An arc ends where three or more boundaries meet, or where what lies across changes.
            var junctions = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (degree[vertices[i]] != 2 || across[(i - 1 + n) % n] != across[i]) junctions.Add(i);
            }

            var run = new List<int>();
            int runs = Math.Max(1, junctions.Count);
            for (int j = 0; j < runs; j++)
            {
                // With no junction at all, the whole ring is one arc that closes on itself.
                int start = junctions.Count > 0 ? junctions[j] : 0;
                int end = junctions.Count > 0 ? junctions[(j + 1) % junctions.Count] : 0;

                run.Clear();
                int i = start;
                do
                {
                    run.Add(vertices[i]);
                    i = (i + 1) % n;
                }
                while (i != end);
                run.Add(vertices[end]);

                // The group on the other side has usually been here first, walking the other way.
                if (arcOfEdge.TryGetValue(Key(run[0], run[1]), out int existing) &&
                    arcs[existing].vertices.Length == run.Count &&
                    arcs[existing].right == group)
                {
                    ring.arcRefs.Add(~existing);
                    continue;
                }

                if (arcOfEdge.ContainsKey(Key(run[0], run[1]))) report.arcMismatches++;

                var arc = new ArcBuild
                {
                    vertices = run.ToArray(),
                    left = group,
                    right = Math.Max(across[start], -1),
                    seam = across[start] == -2,
                    tolerance = options.simplifyTolerance,
                };

                for (int k = 0; k + 1 < arc.vertices.Length; k++) arcOfEdge[Key(arc.vertices[k], arc.vertices[k + 1])] = arcs.Count;
                ring.arcRefs.Add(arcs.Count);
                arcs.Add(arc);
            }
        }

        // ---- Simplification -------------------------------------------------------------------------

        void EnsureProjected()
        {
            if (projectedY != null && projectedY.Length == ys.Count) return;

            // Simplify in map space, so the tolerance means the same on screen at every latitude.
            projectedY = new double[ys.Count];
            for (int i = 0; i < projectedY.Length; i++)
            {
                double phi = Math.Max(-90.0, Math.Min(90.0, ys[i])) * Deg2Rad;
                projectedY[i] = 1.25 * Math.Log(Math.Tan(Math.PI / 4.0 + 0.4 * phi)) * Rad2Deg;
            }
        }

        /// <summary>Douglas-Peucker: keeps the points that matter to an arc's shape. The two ends always stay.</summary>
        int[] Simplify(ArcBuild arc)
        {
            int[] vertices = arc.vertices;
            int n = vertices.Length;
            if (arc.tolerance <= 0 || n <= 2) return vertices;

            var keep = new bool[n];
            keep[0] = keep[n - 1] = true;

            if (vertices[0] == vertices[n - 1])
            {
                // A loop has no chord to measure from, so split it at the point furthest from its start.
                int far = 1;
                double farthest = -1;
                for (int i = 1; i < n - 1; i++)
                {
                    double d = SquaredDistance(vertices[i], vertices[0]);
                    if (d > farthest)
                    {
                        farthest = d;
                        far = i;
                    }
                }

                keep[far] = true;
                SimplifyRange(vertices, 0, far, arc.tolerance, keep);
                SimplifyRange(vertices, far, n - 1, arc.tolerance, keep);

                // A loop needs three corners to enclose anything.
                int corners = 0;
                foreach (bool kept in keep)
                {
                    if (kept) corners++;
                }

                if (corners < 4 && n >= 4)
                {
                    int third = -1;
                    double widest = -1;
                    for (int i = 1; i < n - 1; i++)
                    {
                        if (keep[i]) continue;
                        double d = SquaredDistanceToSegment(vertices[i], vertices[0], vertices[far]);
                        if (d > widest)
                        {
                            widest = d;
                            third = i;
                        }
                    }

                    if (third >= 0) keep[third] = true;
                }
            }
            else
            {
                SimplifyRange(vertices, 0, n - 1, arc.tolerance, keep);
            }

            var result = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (keep[i]) result.Add(vertices[i]);
            }

            return result.ToArray();
        }

        void SimplifyRange(int[] vertices, int first, int last, double tolerance, bool[] keep)
        {
            double limit = tolerance * tolerance;
            var stack = new Stack<(int, int)>();
            stack.Push((first, last));
            while (stack.Count > 0)
            {
                (int a, int b) = stack.Pop();
                if (b <= a + 1) continue;

                int worst = -1;
                double worstDistance = -1;
                for (int i = a + 1; i < b; i++)
                {
                    double d = SquaredDistanceToSegment(vertices[i], vertices[a], vertices[b]);
                    if (d > worstDistance)
                    {
                        worstDistance = d;
                        worst = i;
                    }
                }

                if (worstDistance <= limit) continue;
                keep[worst] = true;
                stack.Push((a, worst));
                stack.Push((worst, b));
            }
        }

        double SquaredDistance(int a, int b)
        {
            double dx = xs[a] - xs[b];
            double dy = projectedY[a] - projectedY[b];
            return dx * dx + dy * dy;
        }

        double SquaredDistanceToSegment(int point, int a, int b)
        {
            double ax = xs[a], ay = projectedY[a];
            double dx = xs[b] - ax, dy = projectedY[b] - ay;
            double px = xs[point] - ax, py = projectedY[point] - ay;
            double lengthSquared = dx * dx + dy * dy;
            if (lengthSquared > 0)
            {
                double t = Math.Max(0, Math.Min(1, (px * dx + py * dy) / lengthSquared));
                px -= t * dx;
                py -= t * dy;
            }

            return px * px + py * py;
        }

        /// <summary>
        /// Simplifying arcs one at a time can flatten a small ring to nothing or push two boundaries
        /// through each other. Wherever that happened, the arcs involved get half their tolerance and
        /// are simplified again, until nothing is broken.
        /// </summary>
        void Repair(List<ArcBuild> arcs, List<List<TracedRing>>[] polygonsByGroup, TopologyOptions options, TopologyReport report)
        {
            if (options.simplifyTolerance <= 0) return;

            var relaxed = new HashSet<int>();
            var everRelaxed = new HashSet<int>();
            for (int pass = 0; pass < options.maxRepairPasses; pass++)
            {
                relaxed.Clear();

                foreach (List<List<TracedRing>> polygons in polygonsByGroup)
                {
                    foreach (List<TracedRing> polygon in polygons)
                    {
                        foreach (TracedRing ring in polygon)
                        {
                            if (RingSurvived(ring, arcs)) continue;
                            foreach (int arcRef in ring.arcRefs) relaxed.Add(MapGeometry.ArcIndex(arcRef));
                        }
                    }
                }

                report.remainingCrossings = FindCrossings(arcs, relaxed);
                if (relaxed.Count == 0) break;

                report.repairPasses = pass + 1;
                foreach (int index in relaxed)
                {
                    ArcBuild arc = arcs[index];
                    arc.tolerance = arc.tolerance * 0.5 < options.simplifyTolerance / 64 ? 0 : arc.tolerance * 0.5;
                    arc.kept = Simplify(arc);
                    everRelaxed.Add(index);
                }
            }

            report.relaxedArcs = everRelaxed.Count;

            // Out of passes: count what is actually left rather than what the last pass started with.
            if (relaxed.Count > 0) report.remainingCrossings = FindCrossings(arcs, new HashSet<int>());
        }

        /// <summary>Whether a ring still has an inside, facing the same way, once its arcs are simplified.</summary>
        bool RingSurvived(TracedRing ring, List<ArcBuild> arcs)
        {
            int count = 0;
            double area = 0;
            int first = -1;
            int previous = -1;
            foreach (int arcRef in ring.arcRefs)
            {
                int[] kept = arcs[MapGeometry.ArcIndex(arcRef)].kept;
                bool reversed = MapGeometry.IsReversed(arcRef);
                for (int k = 0; k < kept.Length - 1; k++)
                {
                    int vertex = reversed ? kept[kept.Length - 1 - k] : kept[k];
                    if (first < 0) first = vertex;
                    if (previous >= 0) area += xs[previous] * projectedY[vertex] - xs[vertex] * projectedY[previous];
                    previous = vertex;
                    count++;
                }
            }

            if (count < 3) return false;
            area += xs[previous] * projectedY[first] - xs[first] * projectedY[previous];
            return area != 0 && (area > 0) == (ring.signedArea > 0);
        }

        /// <summary>Finds simplified boundaries that cross, adds their arcs to <paramref name="relaxed"/>, and returns how many crossings there were.</summary>
        int FindCrossings(List<ArcBuild> arcs, HashSet<int> relaxed)
        {
            const double cellSize = 0.5;

            var segmentArc = new List<int>();
            var segmentFrom = new List<int>();
            var segmentTo = new List<int>();
            var cells = new Dictionary<long, List<int>>(new PairComparer());

            for (int a = 0; a < arcs.Count; a++)
            {
                int[] kept = arcs[a].kept;
                for (int k = 0; k + 1 < kept.Length; k++)
                {
                    int segment = segmentArc.Count;
                    segmentArc.Add(a);
                    segmentFrom.Add(kept[k]);
                    segmentTo.Add(kept[k + 1]);

                    double x0 = xs[kept[k]], x1 = xs[kept[k + 1]];
                    double y0 = projectedY[kept[k]], y1 = projectedY[kept[k + 1]];
                    int minX = (int)Math.Floor(Math.Min(x0, x1) / cellSize), maxX = (int)Math.Floor(Math.Max(x0, x1) / cellSize);
                    int minY = (int)Math.Floor(Math.Min(y0, y1) / cellSize), maxY = (int)Math.Floor(Math.Max(y0, y1) / cellSize);
                    for (int cx = minX; cx <= maxX; cx++)
                    {
                        for (int cy = minY; cy <= maxY; cy++)
                        {
                            long cell = ((long)cx << 32) | (uint)cy;
                            if (!cells.TryGetValue(cell, out List<int> members)) cells.Add(cell, members = new List<int>());
                            members.Add(segment);
                        }
                    }
                }
            }

            int crossings = 0;
            foreach (List<int> members in cells.Values)
            {
                for (int i = 0; i < members.Count; i++)
                {
                    int s = members[i];
                    int a = segmentFrom[s], b = segmentTo[s];
                    double ax = xs[a], ay = projectedY[a], bx = xs[b], by = projectedY[b];

                    for (int j = i + 1; j < members.Count; j++)
                    {
                        int t = members[j];
                        int c = segmentFrom[t], d = segmentTo[t];
                        if (a == c || a == d || b == c || b == d) continue; // neighbours along a boundary share an end

                        double cx = xs[c], cy = projectedY[c], dx = xs[d], dy = projectedY[d];
                        if (Math.Max(ax, bx) < Math.Min(cx, dx) || Math.Max(cx, dx) < Math.Min(ax, bx)) continue;
                        if (Math.Max(ay, by) < Math.Min(cy, dy) || Math.Max(cy, dy) < Math.Min(ay, by)) continue;

                        double o1 = Orient(ax, ay, bx, by, cx, cy);
                        double o2 = Orient(ax, ay, bx, by, dx, dy);
                        double o3 = Orient(cx, cy, dx, dy, ax, ay);
                        double o4 = Orient(cx, cy, dx, dy, bx, by);
                        if (o1 == 0 || o2 == 0 || o3 == 0 || o4 == 0) continue;
                        if ((o1 > 0) == (o2 > 0) || (o3 > 0) == (o4 > 0)) continue;

                        crossings++;
                        relaxed.Add(segmentArc[s]);
                        relaxed.Add(segmentArc[t]);
                    }
                }
            }

            return crossings;
        }

        static double Orient(double ax, double ay, double bx, double by, double cx, double cy)
        {
            return (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        }

        // ---- Output ---------------------------------------------------------------------------------

        MapGeometry Emit(List<ArcBuild> arcs, List<List<TracedRing>>[] polygonsByGroup, int groupCount, TopologyReport report)
        {
            var arcLonLat = new List<Vector2>();
            var arcInfos = new ArcInfo[arcs.Count];
            var scratch = new List<Vector2>();

            for (int a = 0; a < arcs.Count; a++)
            {
                ArcBuild arc = arcs[a];

                // Points this close together are the same point once stored as floats.
                scratch.Clear();
                foreach (int vertex in arc.kept)
                {
                    var point = new Vector2((float)xs[vertex], (float)ys[vertex]);
                    if (scratch.Count == 0 || scratch[scratch.Count - 1] != point) scratch.Add(point);
                }

                bool loop = arc.kept[0] == arc.kept[arc.kept.Length - 1];
                if (scratch.Count < (loop ? 4 : 2))
                {
                    scratch.Clear();
                    foreach (int vertex in arc.kept) scratch.Add(new Vector2((float)xs[vertex], (float)ys[vertex]));
                }

                arcInfos[a] = new ArcInfo
                {
                    firstPoint = arcLonLat.Count,
                    pointCount = scratch.Count,
                    left = arc.left,
                    right = arc.right,
                    seam = arc.seam,
                };
                arcLonLat.AddRange(scratch);

                if (arc.seam) report.seamArcs++;
                else if (arc.right < 0) report.coastArcs++;
                else report.borderArcs++;
            }

            var arcRefs = new List<int>();
            var rings = new List<RingInfo>();
            var polygons = new List<PolygonInfo>();
            var provinces = new ProvinceShape[groupCount];

            for (int g = 0; g < groupCount; g++)
            {
                provinces[g].firstPolygon = polygons.Count;
                foreach (List<TracedRing> polygon in polygonsByGroup[g])
                {
                    int firstRing = rings.Count;
                    for (int r = 0; r < polygon.Count; r++)
                    {
                        rings.Add(new RingInfo
                        {
                            firstArcRef = arcRefs.Count,
                            arcRefCount = polygon[r].arcRefs.Count,
                            polygon = polygons.Count,
                            isHole = r > 0,
                        });
                        arcRefs.AddRange(polygon[r].arcRefs);
                    }

                    polygons.Add(new PolygonInfo { firstRing = firstRing, ringCount = polygon.Count, province = g });
                }

                provinces[g].polygonCount = polygons.Count - provinces[g].firstPolygon;
            }

            var geometry = new MapGeometry
            {
                ArcLonLat = arcLonLat.ToArray(),
                Arcs = arcInfos,
                ArcRefs = arcRefs.ToArray(),
                Rings = rings.ToArray(),
                Polygons = polygons.ToArray(),
                Provinces = provinces,
                Triangles = Array.Empty<int>(),
            };
            geometry.ComputeDerived();

            report.arcs = arcs.Count;
            report.arcPoints = arcLonLat.Count;
            report.rings = rings.Count;
            report.polygons = polygons.Count;
            report.points = geometry.Points.Length;
            return geometry;
        }

        /// <summary>Triangulates each polygon in map space, the space it is drawn in.</summary>
        static void Triangulate(MapGeometry geometry, TopologyReport report)
        {
            var triangles = new List<int>(geometry.Points.Length * 3);
            for (int p = 0; p < geometry.Polygons.Length; p++)
            {
                ref PolygonInfo polygon = ref geometry.Polygons[p];
                int firstPoint = geometry.Rings[polygon.firstRing].firstPoint;
                int pointCount = 0;
                int[] holes = polygon.ringCount > 1 ? new int[polygon.ringCount - 1] : null;
                for (int r = 0; r < polygon.ringCount; r++)
                {
                    if (r > 0) holes[r - 1] = pointCount;
                    pointCount += geometry.Rings[polygon.firstRing + r].pointCount;
                }

                var coords = new double[pointCount * 2];
                for (int i = 0; i < pointCount; i++)
                {
                    coords[i * 2] = geometry.Points[firstPoint + i].x;
                    coords[i * 2 + 1] = geometry.Points[firstPoint + i].y;
                }

                List<int> local = Earcut.Triangulate(coords, holes);
                polygon.indexCount = local.Count;
                if (local.Count == 0)
                {
                    report.untriangulatedPolygons++;
                    continue;
                }

                report.maxTriangulationDeviation = Math.Max(report.maxTriangulationDeviation, Earcut.Deviation(coords, holes, local));
                foreach (int index in local) triangles.Add(firstPoint + index);
            }

            geometry.Triangles = triangles.ToArray();
            geometry.ComputeDerived();
            report.triangles = geometry.Triangles.Length / 3;
        }

        // ---- Measuring ------------------------------------------------------------------------------

        /// <summary>Twice the signed area of a ring in the longitude/latitude plane; positive when counter-clockwise.</summary>
        double SignedArea(int[] ring)
        {
            double sum = 0;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i, i++)
            {
                sum += xs[ring[j]] * ys[ring[i]] - xs[ring[i]] * ys[ring[j]];
            }

            return sum;
        }

        /// <summary>The area a ring encloses on the sphere, in square kilometres.</summary>
        double SphericalArea(int[] ring)
        {
            double sum = 0;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i, i++)
            {
                double fromLat = ys[ring[j]] * Deg2Rad;
                double toLat = ys[ring[i]] * Deg2Rad;
                sum += (xs[ring[i]] - xs[ring[j]]) * Deg2Rad * (2 + Math.Sin(fromLat) + Math.Sin(toLat));
            }

            return Math.Abs(sum) * EarthRadiusKm * EarthRadiusKm / 2;
        }
    }
}
