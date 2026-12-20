// Polygon triangulation by ear clipping.
//
// C# port of mapbox/earcut (https://github.com/mapbox/earcut), used under the ISC License:
//
// Copyright (c) 2016, Mapbox
//
// Permission to use, copy, modify, and/or distribute this software for any purpose
// with or without fee is hereby granted, provided that the above copyright notice
// and this permission notice appear in all copies.
//
// THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH
// REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND
// FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT,
// INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS
// OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER
// TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF
// THIS SOFTWARE.

using System;
using System.Collections.Generic;

namespace GrandStrat.Geometry
{
    /// <summary>
    /// Triangulates simple polygons, with optional holes, given as flat x,y arrays.
    /// </summary>
    public static class Earcut
    {
        sealed class Node
        {
            public readonly int i;       // vertex index in the input
            public readonly double x, y;
            public Node prev, next;      // ring neighbours
            public int z;                // z-order curve value
            public Node prevZ, nextZ;    // z-order neighbours
            public bool steiner;

            public Node(int i, double x, double y)
            {
                this.i = i;
                this.x = x;
                this.y = y;
            }
        }

        /// <summary>
        /// Triangulates a polygon.
        /// </summary>
        /// <param name="data">Vertex coordinates as x0, y0, x1, y1, ... The outer ring comes first, then each hole.</param>
        /// <param name="holeIndices">Vertex index at which each hole starts, or null when there are none.</param>
        /// <returns>Vertex indices, three per triangle.</returns>
        public static List<int> Triangulate(double[] data, int[] holeIndices = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            int vertexCount = data.Length / 2;
            bool hasHoles = holeIndices != null && holeIndices.Length > 0;
            int outerLen = hasHoles ? holeIndices[0] : vertexCount;
            var triangles = new List<int>(Math.Max(0, (vertexCount - 2) * 3));

            Node outerNode = LinkedList(data, 0, outerLen, true);
            if (outerNode == null || outerNode.next == outerNode.prev) return triangles;

            if (hasHoles) outerNode = EliminateHoles(data, holeIndices, vertexCount, outerNode);

            double minX = 0, minY = 0, invSize = 0;

            // For anything but small shapes, hash points along a z-order curve to speed up the ear checks.
            if (vertexCount > 80)
            {
                double maxX, maxY;
                minX = maxX = data[0];
                minY = maxY = data[1];
                for (int i = 1; i < outerLen; i++)
                {
                    double x = data[i * 2];
                    double y = data[i * 2 + 1];
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }

                invSize = Math.Max(maxX - minX, maxY - minY);
                invSize = invSize != 0 ? 32767 / invSize : 0;
            }

            EarcutLinked(outerNode, triangles, minX, minY, invSize, 0);
            return triangles;
        }

        /// <summary>
        /// Relative difference between the polygon's area and the summed area of its triangles.
        /// Zero means the triangulation covers the polygon exactly.
        /// </summary>
        public static double Deviation(double[] data, int[] holeIndices, IReadOnlyList<int> triangles)
        {
            int vertexCount = data.Length / 2;
            bool hasHoles = holeIndices != null && holeIndices.Length > 0;
            int outerLen = hasHoles ? holeIndices[0] : vertexCount;

            double polygonArea = Math.Abs(SignedArea(data, 0, outerLen));
            if (hasHoles)
            {
                for (int i = 0; i < holeIndices.Length; i++)
                {
                    int start = holeIndices[i];
                    int end = i < holeIndices.Length - 1 ? holeIndices[i + 1] : vertexCount;
                    polygonArea -= Math.Abs(SignedArea(data, start, end));
                }
            }

            double trianglesArea = 0;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i] * 2;
                int b = triangles[i + 1] * 2;
                int c = triangles[i + 2] * 2;
                trianglesArea += Math.Abs(
                    (data[a] - data[c]) * (data[b + 1] - data[a + 1]) -
                    (data[a] - data[b]) * (data[c + 1] - data[a + 1]));
            }

            if (polygonArea == 0 && trianglesArea == 0) return 0;
            return Math.Abs((trianglesArea - polygonArea) / polygonArea);
        }

        // Creates a circular doubly linked list from polygon points in the specified winding order.
        static Node LinkedList(double[] data, int start, int end, bool clockwise)
        {
            Node last = null;

            if (clockwise == (SignedArea(data, start, end) > 0))
            {
                for (int i = start; i < end; i++) last = InsertNode(i, data[i * 2], data[i * 2 + 1], last);
            }
            else
            {
                for (int i = end - 1; i >= start; i--) last = InsertNode(i, data[i * 2], data[i * 2 + 1], last);
            }

            if (last != null && Equal(last, last.next))
            {
                RemoveNode(last);
                last = last.next;
            }

            return last;
        }

        // Eliminates colinear or duplicate points.
        static Node FilterPoints(Node start, Node end = null)
        {
            if (start == null) return null;
            if (end == null) end = start;

            Node p = start;
            bool again;
            do
            {
                again = false;

                if (!p.steiner && (Equal(p, p.next) || Area(p.prev, p, p.next) == 0))
                {
                    RemoveNode(p);
                    p = end = p.prev;
                    if (p == p.next) break;
                    again = true;
                }
                else
                {
                    p = p.next;
                }
            } while (again || p != end);

            return end;
        }

        // Main ear slicing loop which triangulates a polygon given as a linked list.
        static void EarcutLinked(Node ear, List<int> triangles, double minX, double minY, double invSize, int pass)
        {
            if (ear == null) return;

            // Interlink polygon nodes in z-order.
            if (pass == 0 && invSize != 0) IndexCurve(ear, minX, minY, invSize);

            Node stop = ear;

            // Iterate through ears, slicing them one by one.
            while (ear.prev != ear.next)
            {
                Node prev = ear.prev;
                Node next = ear.next;

                if (invSize != 0 ? IsEarHashed(ear, minX, minY, invSize) : IsEar(ear))
                {
                    triangles.Add(prev.i);
                    triangles.Add(ear.i);
                    triangles.Add(next.i);

                    RemoveNode(ear);

                    // Skipping the next vertex leads to fewer sliver triangles.
                    ear = next.next;
                    stop = next.next;
                    continue;
                }

                ear = next;

                // We looped through the whole remaining polygon and found no more ears.
                if (ear == stop)
                {
                    if (pass == 0)
                    {
                        // Try filtering points and slicing again.
                        EarcutLinked(FilterPoints(ear), triangles, minX, minY, invSize, 1);
                    }
                    else if (pass == 1)
                    {
                        // Try curing all small self-intersections locally.
                        ear = CureLocalIntersections(FilterPoints(ear), triangles);
                        EarcutLinked(ear, triangles, minX, minY, invSize, 2);
                    }
                    else if (pass == 2)
                    {
                        // As a last resort, try splitting the remaining polygon into two.
                        SplitEarcut(ear, triangles, minX, minY, invSize);
                    }

                    break;
                }
            }
        }

        // Checks whether a polygon node forms a valid ear with adjacent nodes.
        static bool IsEar(Node ear)
        {
            Node a = ear.prev, b = ear, c = ear.next;

            if (Area(a, b, c) >= 0) return false; // reflex, can't be an ear

            double ax = a.x, bx = b.x, cx = c.x, ay = a.y, by = b.y, cy = c.y;

            // Triangle bounding box.
            double x0 = ax < bx ? (ax < cx ? ax : cx) : (bx < cx ? bx : cx);
            double y0 = ay < by ? (ay < cy ? ay : cy) : (by < cy ? by : cy);
            double x1 = ax > bx ? (ax > cx ? ax : cx) : (bx > cx ? bx : cx);
            double y1 = ay > by ? (ay > cy ? ay : cy) : (by > cy ? by : cy);

            // Make sure no other point lies inside the potential ear.
            Node p = c.next;
            while (p != a)
            {
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 &&
                    PointInTriangle(ax, ay, bx, by, cx, cy, p.x, p.y) &&
                    Area(p.prev, p, p.next) >= 0) return false;
                p = p.next;
            }

            return true;
        }

        static bool IsEarHashed(Node ear, double minX, double minY, double invSize)
        {
            Node a = ear.prev, b = ear, c = ear.next;

            if (Area(a, b, c) >= 0) return false; // reflex, can't be an ear

            double ax = a.x, bx = b.x, cx = c.x, ay = a.y, by = b.y, cy = c.y;

            // Triangle bounding box.
            double x0 = ax < bx ? (ax < cx ? ax : cx) : (bx < cx ? bx : cx);
            double y0 = ay < by ? (ay < cy ? ay : cy) : (by < cy ? by : cy);
            double x1 = ax > bx ? (ax > cx ? ax : cx) : (bx > cx ? bx : cx);
            double y1 = ay > by ? (ay > cy ? ay : cy) : (by > cy ? by : cy);

            // z-order range for the current triangle bounding box.
            int minZ = ZOrder(x0, y0, minX, minY, invSize);
            int maxZ = ZOrder(x1, y1, minX, minY, invSize);

            Node p = ear.prevZ;
            Node n = ear.nextZ;

            // Look for points inside the triangle in both directions.
            while (p != null && p.z >= minZ && n != null && n.z <= maxZ)
            {
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 && p != a && p != c &&
                    PointInTriangle(ax, ay, bx, by, cx, cy, p.x, p.y) && Area(p.prev, p, p.next) >= 0) return false;
                p = p.prevZ;

                if (n.x >= x0 && n.x <= x1 && n.y >= y0 && n.y <= y1 && n != a && n != c &&
                    PointInTriangle(ax, ay, bx, by, cx, cy, n.x, n.y) && Area(n.prev, n, n.next) >= 0) return false;
                n = n.nextZ;
            }

            // Look for remaining points in decreasing z-order.
            while (p != null && p.z >= minZ)
            {
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 && p != a && p != c &&
                    PointInTriangle(ax, ay, bx, by, cx, cy, p.x, p.y) && Area(p.prev, p, p.next) >= 0) return false;
                p = p.prevZ;
            }

            // Look for remaining points in increasing z-order.
            while (n != null && n.z <= maxZ)
            {
                if (n.x >= x0 && n.x <= x1 && n.y >= y0 && n.y <= y1 && n != a && n != c &&
                    PointInTriangle(ax, ay, bx, by, cx, cy, n.x, n.y) && Area(n.prev, n, n.next) >= 0) return false;
                n = n.nextZ;
            }

            return true;
        }

        // Goes through all polygon nodes and cures small local self-intersections.
        static Node CureLocalIntersections(Node start, List<int> triangles)
        {
            Node p = start;
            do
            {
                Node a = p.prev;
                Node b = p.next.next;

                if (!Equal(a, b) && Intersects(a, p, p.next, b) && LocallyInside(a, b) && LocallyInside(b, a))
                {
                    triangles.Add(a.i);
                    triangles.Add(p.i);
                    triangles.Add(b.i);

                    // Remove the two nodes involved.
                    RemoveNode(p);
                    RemoveNode(p.next);

                    p = start = b;
                }

                p = p.next;
            } while (p != start);

            return FilterPoints(p);
        }

        // Tries splitting the polygon into two and triangulating them independently.
        static void SplitEarcut(Node start, List<int> triangles, double minX, double minY, double invSize)
        {
            // Look for a valid diagonal that divides the polygon into two.
            Node a = start;
            do
            {
                Node b = a.next.next;
                while (b != a.prev)
                {
                    if (a.i != b.i && IsValidDiagonal(a, b))
                    {
                        // Split the polygon in two by the diagonal.
                        Node c = SplitPolygon(a, b);

                        // Filter colinear points around the cuts.
                        a = FilterPoints(a, a.next);
                        c = FilterPoints(c, c.next);

                        // Run earcut on each half.
                        EarcutLinked(a, triangles, minX, minY, invSize, 0);
                        EarcutLinked(c, triangles, minX, minY, invSize, 0);
                        return;
                    }

                    b = b.next;
                }

                a = a.next;
            } while (a != start);
        }

        // Links every hole into the outer loop, producing a single-ring polygon without holes.
        static Node EliminateHoles(double[] data, int[] holeIndices, int vertexCount, Node outerNode)
        {
            var queue = new List<Node>(holeIndices.Length);

            for (int i = 0; i < holeIndices.Length; i++)
            {
                int start = holeIndices[i];
                int end = i < holeIndices.Length - 1 ? holeIndices[i + 1] : vertexCount;
                Node list = LinkedList(data, start, end, false);
                if (list == null) continue;
                if (list == list.next) list.steiner = true;
                queue.Add(GetLeftmost(list));
            }

            queue.Sort((a, b) => a.x.CompareTo(b.x));

            // Process holes from left to right.
            for (int i = 0; i < queue.Count; i++)
            {
                outerNode = EliminateHole(queue[i], outerNode);
            }

            return outerNode;
        }

        // Finds a bridge between vertices that connects a hole with the outer ring, and links it.
        static Node EliminateHole(Node hole, Node outerNode)
        {
            Node bridge = FindHoleBridge(hole, outerNode);
            if (bridge == null) return outerNode;

            Node bridgeReverse = SplitPolygon(bridge, hole);

            // Filter colinear points around the cuts.
            FilterPoints(bridgeReverse, bridgeReverse.next);
            return FilterPoints(bridge, bridge.next);
        }

        // David Eberly's algorithm for finding a bridge between a hole and the outer polygon.
        static Node FindHoleBridge(Node hole, Node outerNode)
        {
            Node p = outerNode;
            double hx = hole.x;
            double hy = hole.y;
            double qx = double.NegativeInfinity;
            Node m = null;

            // Find a segment intersected by a ray from the hole's leftmost point to the left;
            // the segment's endpoint with lesser x will be the potential connection point.
            do
            {
                if (hy <= p.y && hy >= p.next.y && p.next.y != p.y)
                {
                    double x = p.x + (hy - p.y) * (p.next.x - p.x) / (p.next.y - p.y);
                    if (x <= hx && x > qx)
                    {
                        qx = x;
                        m = p.x < p.next.x ? p : p.next;
                        if (x == hx) return m; // hole touches the outer segment; pick the leftmost endpoint
                    }
                }

                p = p.next;
            } while (p != outerNode);

            if (m == null) return null;

            // Look for points inside the triangle of hole point, segment intersection and endpoint;
            // if there are none, we have a valid connection;
            // otherwise choose the point of the minimum angle with the ray as the connection point.
            Node stop = m;
            double mx = m.x;
            double my = m.y;
            double tanMin = double.PositiveInfinity;

            p = m;

            do
            {
                if (hx >= p.x && p.x >= mx && hx != p.x &&
                    PointInTriangle(hy < my ? hx : qx, hy, mx, my, hy < my ? qx : hx, hy, p.x, p.y))
                {
                    double tan = Math.Abs(hy - p.y) / (hx - p.x); // tangential

                    if (LocallyInside(p, hole) &&
                        (tan < tanMin || (tan == tanMin && (p.x > m.x || (p.x == m.x && SectorContainsSector(m, p))))))
                    {
                        m = p;
                        tanMin = tan;
                    }
                }

                p = p.next;
            } while (p != stop);

            return m;
        }

        // Whether the sector in vertex m contains the sector in vertex p in the same coordinates.
        static bool SectorContainsSector(Node m, Node p)
        {
            return Area(m.prev, m, p.prev) < 0 && Area(p.next, m, m.next) < 0;
        }

        // Interlinks polygon nodes in z-order.
        static void IndexCurve(Node start, double minX, double minY, double invSize)
        {
            Node p = start;
            do
            {
                if (p.z == 0) p.z = ZOrder(p.x, p.y, minX, minY, invSize);
                p.prevZ = p.prev;
                p.nextZ = p.next;
                p = p.next;
            } while (p != start);

            p.prevZ.nextZ = null;
            p.prevZ = null;

            SortLinked(p);
        }

        // Simon Tatham's linked list merge sort algorithm.
        static Node SortLinked(Node list)
        {
            int inSize = 1;
            int numMerges;

            do
            {
                Node p = list;
                list = null;
                Node tail = null;
                numMerges = 0;

                while (p != null)
                {
                    numMerges++;
                    Node q = p;
                    int pSize = 0;
                    for (int i = 0; i < inSize; i++)
                    {
                        pSize++;
                        q = q.nextZ;
                        if (q == null) break;
                    }

                    int qSize = inSize;

                    while (pSize > 0 || (qSize > 0 && q != null))
                    {
                        Node e;
                        if (pSize != 0 && (qSize == 0 || q == null || p.z <= q.z))
                        {
                            e = p;
                            p = p.nextZ;
                            pSize--;
                        }
                        else
                        {
                            e = q;
                            q = q.nextZ;
                            qSize--;
                        }

                        if (tail != null) tail.nextZ = e;
                        else list = e;

                        e.prevZ = tail;
                        tail = e;
                    }

                    p = q;
                }

                tail.nextZ = null;
                inSize *= 2;
            } while (numMerges > 1);

            return list;
        }

        // z-order of a point given the coordinates and inverse of the longer side of the data bounding box.
        static int ZOrder(double x, double y, double minX, double minY, double invSize)
        {
            // Coordinates are transformed into the non-negative 15-bit integer range.
            int ix = (int)((x - minX) * invSize);
            int iy = (int)((y - minY) * invSize);

            ix = (ix | (ix << 8)) & 0x00FF00FF;
            ix = (ix | (ix << 4)) & 0x0F0F0F0F;
            ix = (ix | (ix << 2)) & 0x33333333;
            ix = (ix | (ix << 1)) & 0x55555555;

            iy = (iy | (iy << 8)) & 0x00FF00FF;
            iy = (iy | (iy << 4)) & 0x0F0F0F0F;
            iy = (iy | (iy << 2)) & 0x33333333;
            iy = (iy | (iy << 1)) & 0x55555555;

            return ix | (iy << 1);
        }

        // Finds the leftmost node of a polygon ring.
        static Node GetLeftmost(Node start)
        {
            Node p = start;
            Node leftmost = start;
            do
            {
                if (p.x < leftmost.x || (p.x == leftmost.x && p.y < leftmost.y)) leftmost = p;
                p = p.next;
            } while (p != start);

            return leftmost;
        }

        // Checks whether a point lies within a convex triangle.
        static bool PointInTriangle(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        {
            return (cx - px) * (ay - py) >= (ax - px) * (cy - py) &&
                   (ax - px) * (by - py) >= (bx - px) * (ay - py) &&
                   (bx - px) * (cy - py) >= (cx - px) * (by - py);
        }

        // Checks whether a diagonal between two polygon nodes is valid (lies in the polygon interior).
        static bool IsValidDiagonal(Node a, Node b)
        {
            return a.next.i != b.i && a.prev.i != b.i && !IntersectsPolygon(a, b) && // doesn't intersect other edges
                   ((LocallyInside(a, b) && LocallyInside(b, a) && MiddleInside(a, b) && // locally visible
                     (Area(a.prev, a, b.prev) != 0 || Area(a, b.prev, b) != 0)) || // doesn't create opposite-facing sectors
                    (Equal(a, b) && Area(a.prev, a, a.next) > 0 && Area(b.prev, b, b.next) > 0)); // special zero-length case
        }

        // Signed area of a triangle.
        static double Area(Node p, Node q, Node r)
        {
            return (q.y - p.y) * (r.x - q.x) - (q.x - p.x) * (r.y - q.y);
        }

        // Checks whether two points are equal.
        static bool Equal(Node p1, Node p2)
        {
            return p1.x == p2.x && p1.y == p2.y;
        }

        // Checks whether two segments intersect.
        static bool Intersects(Node p1, Node q1, Node p2, Node q2)
        {
            int o1 = Math.Sign(Area(p1, q1, p2));
            int o2 = Math.Sign(Area(p1, q1, q2));
            int o3 = Math.Sign(Area(p2, q2, p1));
            int o4 = Math.Sign(Area(p2, q2, q1));

            if (o1 != o2 && o3 != o4) return true; // general case

            if (o1 == 0 && OnSegment(p1, p2, q1)) return true; // p1, q1 and p2 are colinear and p2 lies on p1q1
            if (o2 == 0 && OnSegment(p1, q2, q1)) return true; // p1, q1 and q2 are colinear and q2 lies on p1q1
            if (o3 == 0 && OnSegment(p2, p1, q2)) return true; // p2, q2 and p1 are colinear and p1 lies on p2q2
            if (o4 == 0 && OnSegment(p2, q1, q2)) return true; // p2, q2 and q1 are colinear and q1 lies on p2q2

            return false;
        }

        // For colinear points p, q, r, checks whether point q lies on segment pr.
        static bool OnSegment(Node p, Node q, Node r)
        {
            return q.x <= Math.Max(p.x, r.x) && q.x >= Math.Min(p.x, r.x) &&
                   q.y <= Math.Max(p.y, r.y) && q.y >= Math.Min(p.y, r.y);
        }

        // Checks whether a polygon diagonal intersects any polygon segments.
        static bool IntersectsPolygon(Node a, Node b)
        {
            Node p = a;
            do
            {
                if (p.i != a.i && p.next.i != a.i && p.i != b.i && p.next.i != b.i &&
                    Intersects(p, p.next, a, b)) return true;
                p = p.next;
            } while (p != a);

            return false;
        }

        // Checks whether a polygon diagonal is locally inside the polygon.
        static bool LocallyInside(Node a, Node b)
        {
            return Area(a.prev, a, a.next) < 0
                ? Area(a, b, a.next) >= 0 && Area(a, a.prev, b) >= 0
                : Area(a, b, a.prev) < 0 || Area(a, a.next, b) < 0;
        }

        // Checks whether the middle point of a polygon diagonal is inside the polygon.
        static bool MiddleInside(Node a, Node b)
        {
            Node p = a;
            bool inside = false;
            double px = (a.x + b.x) / 2;
            double py = (a.y + b.y) / 2;
            do
            {
                if (((p.y > py) != (p.next.y > py)) && p.next.y != p.y &&
                    (px < (p.next.x - p.x) * (py - p.y) / (p.next.y - p.y) + p.x))
                {
                    inside = !inside;
                }

                p = p.next;
            } while (p != a);

            return inside;
        }

        // Links two polygon vertices with a bridge. If the vertices belong to the same ring, it splits
        // the polygon into two; if one belongs to the outer ring and the other to a hole, it merges them
        // into a single ring.
        static Node SplitPolygon(Node a, Node b)
        {
            var a2 = new Node(a.i, a.x, a.y);
            var b2 = new Node(b.i, b.x, b.y);
            Node an = a.next;
            Node bp = b.prev;

            a.next = b;
            b.prev = a;

            a2.next = an;
            an.prev = a2;

            b2.next = a2;
            a2.prev = b2;

            bp.next = b2;
            b2.prev = bp;

            return b2;
        }

        // Creates a node and optionally links it with the previous one (in a circular doubly linked list).
        static Node InsertNode(int i, double x, double y, Node last)
        {
            var p = new Node(i, x, y);

            if (last == null)
            {
                p.prev = p;
                p.next = p;
            }
            else
            {
                p.next = last.next;
                p.prev = last;
                last.next.prev = p;
                last.next = p;
            }

            return p;
        }

        static void RemoveNode(Node p)
        {
            p.next.prev = p.prev;
            p.prev.next = p.next;

            if (p.prevZ != null) p.prevZ.nextZ = p.nextZ;
            if (p.nextZ != null) p.nextZ.prevZ = p.prevZ;
        }

        static double SignedArea(double[] data, int start, int end)
        {
            double sum = 0;
            for (int i = start, j = end - 1; i < end; i++)
            {
                sum += (data[j * 2] - data[i * 2]) * (data[i * 2 + 1] + data[j * 2 + 1]);
                j = i;
            }

            return sum;
        }
    }
}
