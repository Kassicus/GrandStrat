using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// A stretch of boundary between two junctions: the whole border two provinces share, or a run of
    /// coast. Every boundary on the map is stored once, as an arc, and the provinces either side of it
    /// both refer to it. That is what lets borders be redrawn when a province changes hands.
    /// </summary>
    public struct ArcInfo
    {
        public int firstPoint;
        public int pointCount;

        /// <summary>The province on the left when walking the arc from its first point to its last.</summary>
        public int left;

        /// <summary>The province on the right, or -1 where there is none (coast, or a seam).</summary>
        public int right;

        /// <summary>An artificial edge where a shape was cut at the antimeridian or closed along a pole. Never drawn.</summary>
        public bool seam;

        /// <summary>True where the arc separates land from water.</summary>
        public bool IsCoast => right < 0 && !seam;

        /// <summary>True where the arc separates two provinces.</summary>
        public bool IsInterior => right >= 0;

        /// <summary>The province on the other side of the arc from <paramref name="province"/>, or -1.</summary>
        public int Other(int province)
        {
            return left == province ? right : left;
        }
    }

    public struct RingInfo
    {
        /// <summary>The ring's arcs, as a run of entries in <see cref="MapGeometry.ArcRefs"/>.</summary>
        public int firstArcRef;
        public int arcRefCount;
        public int polygon;
        public bool isHole;

        // Derived on load: the ring's points in MapGeometry.Points.
        public int firstPoint;
        public int pointCount;
    }

    public struct PolygonInfo
    {
        public int firstRing;
        public int ringCount;
        public int province;

        /// <summary>Number of triangle indices the polygon has in <see cref="MapGeometry.Triangles"/>.</summary>
        public int indexCount;

        // Derived on load.
        public int firstIndex;
        public Rect bounds;
        public float area;
    }

    public struct ProvinceShape
    {
        public int firstPolygon;
        public int polygonCount;

        // Derived on load.
        public int firstPoint;
        public int pointCount;
        public int firstIndex;
        public int indexCount;
        public Rect bounds;
        public int largestPolygon;
    }

    /// <summary>
    /// The shapes of every province, stored as a topology: arcs (shared boundaries), rings made of
    /// arcs, polygons made of rings, and provinces made of polygons, plus a triangulation of each
    /// polygon. Arc points are stored as longitude/latitude and projected on load.
    ///
    /// Layout: rings are grouped by polygon (outer ring first, then holes) and polygons by province.
    /// Provinces are in the same order as <see cref="WorldMapData.provinces"/>.
    /// </summary>
    public sealed class MapGeometry
    {
        const uint Magic = 0x474D5347; // "GSMG"
        public const int FormatVersion = 2;

        /// <summary>Arc points as (longitude, latitude) in degrees.</summary>
        public Vector2[] ArcLonLat;

        /// <summary>Arc points in map space. Same indexing as <see cref="ArcLonLat"/>.</summary>
        public Vector2[] ArcPoints;

        public ArcInfo[] Arcs;

        /// <summary>
        /// The arcs each ring is made of, in order. A value of zero or more is an arc walked forwards;
        /// a negative value is the arc <c>~value</c> walked backwards.
        /// </summary>
        public int[] ArcRefs;

        public RingInfo[] Rings;
        public PolygonInfo[] Polygons;
        public ProvinceShape[] Provinces;

        /// <summary>Ring points in map space, built from the arcs on load. Rings never repeat their first point.</summary>
        public Vector2[] Points;

        /// <summary>Triangle list indexing into <see cref="Points"/>.</summary>
        public int[] Triangles;

        /// <summary>Bounds of all points in map space.</summary>
        public Rect Bounds { get; private set; }

        public int ProvinceCount => Provinces.Length;

        public static int ArcIndex(int arcRef)
        {
            return arcRef < 0 ? ~arcRef : arcRef;
        }

        public static bool IsReversed(int arcRef)
        {
            return arcRef < 0;
        }

        /// <summary>Index of the point that follows <paramref name="pointIndex"/> in its ring.</summary>
        public static int NextInRing(in RingInfo ring, int pointIndex)
        {
            int next = pointIndex + 1;
            return next == ring.firstPoint + ring.pointCount ? ring.firstPoint : next;
        }

        /// <summary>Adds the arcs that bound a province to <paramref name="results"/>. Each arc is listed once.</summary>
        public void GetProvinceArcs(int province, List<int> results)
        {
            ProvinceShape shape = Provinces[province];
            for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
            {
                PolygonInfo polygon = Polygons[p];
                for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                {
                    RingInfo ring = Rings[r];
                    for (int a = ring.firstArcRef; a < ring.firstArcRef + ring.arcRefCount; a++)
                    {
                        results.Add(ArcIndex(ArcRefs[a]));
                    }
                }
            }
        }

        /// <summary>
        /// Projects the arcs, lays each ring's points out from its arcs, and measures everything.
        /// Call after filling the stored arrays.
        /// </summary>
        public void ComputeDerived()
        {
            ArcPoints = new Vector2[ArcLonLat.Length];
            for (int i = 0; i < ArcLonLat.Length; i++) ArcPoints[i] = MapProjection.Project(ArcLonLat[i]);

            // Ring points: each arc contributes all its points but the last, which the next arc starts with.
            int total = 0;
            for (int r = 0; r < Rings.Length; r++)
            {
                ref RingInfo ring = ref Rings[r];
                int count = 0;
                for (int a = ring.firstArcRef; a < ring.firstArcRef + ring.arcRefCount; a++)
                {
                    count += Arcs[ArcIndex(ArcRefs[a])].pointCount - 1;
                }

                ring.firstPoint = total;
                ring.pointCount = count;
                total += count;
            }

            Points = new Vector2[total];
            for (int r = 0; r < Rings.Length; r++)
            {
                RingInfo ring = Rings[r];
                int write = ring.firstPoint;
                for (int a = ring.firstArcRef; a < ring.firstArcRef + ring.arcRefCount; a++)
                {
                    int arcRef = ArcRefs[a];
                    ArcInfo arc = Arcs[ArcIndex(arcRef)];
                    if (IsReversed(arcRef))
                    {
                        for (int k = arc.pointCount - 1; k >= 1; k--) Points[write++] = ArcPoints[arc.firstPoint + k];
                    }
                    else
                    {
                        for (int k = 0; k < arc.pointCount - 1; k++) Points[write++] = ArcPoints[arc.firstPoint + k];
                    }
                }
            }

            int index = 0;
            for (int p = 0; p < Polygons.Length; p++)
            {
                ref PolygonInfo polygon = ref Polygons[p];
                polygon.firstIndex = index;
                index += polygon.indexCount;

                RingInfo outer = Rings[polygon.firstRing];
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                double doubleArea = 0;
                int end = outer.firstPoint + outer.pointCount;
                for (int i = outer.firstPoint, j = end - 1; i < end; j = i, i++)
                {
                    Vector2 a = Points[j];
                    Vector2 b = Points[i];
                    doubleArea += (double)a.x * b.y - (double)b.x * a.y;
                    if (b.x < minX) minX = b.x;
                    if (b.y < minY) minY = b.y;
                    if (b.x > maxX) maxX = b.x;
                    if (b.y > maxY) maxY = b.y;
                }

                polygon.bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
                polygon.area = (float)Math.Abs(doubleArea * 0.5);
            }

            float allMinX = float.MaxValue, allMinY = float.MaxValue, allMaxX = float.MinValue, allMaxY = float.MinValue;
            for (int v = 0; v < Provinces.Length; v++)
            {
                ref ProvinceShape province = ref Provinces[v];
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                float largestArea = -1f;
                province.largestPolygon = province.firstPolygon;
                province.pointCount = 0;
                province.indexCount = 0;

                for (int p = province.firstPolygon; p < province.firstPolygon + province.polygonCount; p++)
                {
                    PolygonInfo polygon = Polygons[p];
                    if (p == province.firstPolygon)
                    {
                        province.firstPoint = Rings[polygon.firstRing].firstPoint;
                        province.firstIndex = polygon.firstIndex;
                    }

                    for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
                    {
                        province.pointCount += Rings[r].pointCount;
                    }

                    province.indexCount += polygon.indexCount;

                    Rect b = polygon.bounds;
                    if (b.xMin < minX) minX = b.xMin;
                    if (b.yMin < minY) minY = b.yMin;
                    if (b.xMax > maxX) maxX = b.xMax;
                    if (b.yMax > maxY) maxY = b.yMax;
                    if (polygon.area > largestArea)
                    {
                        largestArea = polygon.area;
                        province.largestPolygon = p;
                    }
                }

                if (province.polygonCount == 0) continue;

                province.bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
                if (minX < allMinX) allMinX = minX;
                if (minY < allMinY) allMinY = minY;
                if (maxX > allMaxX) allMaxX = maxX;
                if (maxY > allMaxY) allMaxY = maxY;
            }

            Bounds = allMinX <= allMaxX ? Rect.MinMaxRect(allMinX, allMinY, allMaxX, allMaxY) : default;
            if (Triangles == null) Triangles = Array.Empty<int>();
        }

        public byte[] ToBytes()
        {
            if (Points == null) ComputeDerived();

            // Triangles are written relative to their polygon's first point, which fits in 16 bits
            // unless a polygon is enormous.
            bool wide = false;
            foreach (PolygonInfo polygon in Polygons)
            {
                int points = 0;
                for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++) points += Rings[r].pointCount;
                if (points > ushort.MaxValue) wide = true;
            }

            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(FormatVersion);
                w.Write(ArcLonLat.Length);
                w.Write(Arcs.Length);
                w.Write(ArcRefs.Length);
                w.Write(Rings.Length);
                w.Write(Polygons.Length);
                w.Write(Provinces.Length);
                w.Write(Triangles.Length);
                w.Write(wide);

                for (int i = 0; i < ArcLonLat.Length; i++)
                {
                    w.Write(ArcLonLat[i].x);
                    w.Write(ArcLonLat[i].y);
                }

                foreach (ArcInfo a in Arcs)
                {
                    w.Write(a.firstPoint);
                    w.Write(a.pointCount);
                    w.Write(a.left);
                    w.Write(a.right);
                    w.Write(a.seam);
                }

                for (int i = 0; i < ArcRefs.Length; i++) w.Write(ArcRefs[i]);

                foreach (RingInfo r in Rings)
                {
                    w.Write(r.firstArcRef);
                    w.Write(r.arcRefCount);
                    w.Write(r.polygon);
                    w.Write(r.isHole);
                }

                foreach (PolygonInfo p in Polygons)
                {
                    w.Write(p.firstRing);
                    w.Write(p.ringCount);
                    w.Write(p.province);
                    w.Write(p.indexCount);
                }

                foreach (ProvinceShape v in Provinces)
                {
                    w.Write(v.firstPolygon);
                    w.Write(v.polygonCount);
                }

                foreach (PolygonInfo p in Polygons)
                {
                    int firstPoint = Rings[p.firstRing].firstPoint;
                    for (int i = p.firstIndex; i < p.firstIndex + p.indexCount; i++)
                    {
                        int local = Triangles[i] - firstPoint;
                        if (wide) w.Write(local);
                        else w.Write((ushort)local);
                    }
                }
            }

            return stream.ToArray();
        }

        public static MapGeometry FromBytes(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));

            using var stream = new MemoryStream(bytes, false);
            using var r = new BinaryReader(stream, Encoding.UTF8);

            if (bytes.Length < 8 || r.ReadUInt32() != Magic) throw new InvalidDataException("Not a GrandStrat map geometry file.");
            int version = r.ReadInt32();
            if (version != FormatVersion)
            {
                throw new InvalidDataException(
                    $"Map geometry is format version {version}, but this build reads version {FormatVersion}. Rebuild the map data.");
            }

            int arcPointCount = r.ReadInt32();
            int arcCount = r.ReadInt32();
            int arcRefCount = r.ReadInt32();
            int ringCount = r.ReadInt32();
            int polygonCount = r.ReadInt32();
            int provinceCount = r.ReadInt32();
            int indexCount = r.ReadInt32();
            bool wide = r.ReadBoolean();

            var g = new MapGeometry
            {
                ArcLonLat = new Vector2[arcPointCount],
                Arcs = new ArcInfo[arcCount],
                ArcRefs = new int[arcRefCount],
                Rings = new RingInfo[ringCount],
                Polygons = new PolygonInfo[polygonCount],
                Provinces = new ProvinceShape[provinceCount],
                Triangles = new int[indexCount],
            };

            for (int i = 0; i < arcPointCount; i++)
            {
                float x = r.ReadSingle();
                float y = r.ReadSingle();
                g.ArcLonLat[i] = new Vector2(x, y);
            }

            for (int i = 0; i < arcCount; i++)
            {
                g.Arcs[i] = new ArcInfo
                {
                    firstPoint = r.ReadInt32(),
                    pointCount = r.ReadInt32(),
                    left = r.ReadInt32(),
                    right = r.ReadInt32(),
                    seam = r.ReadBoolean(),
                };
            }

            for (int i = 0; i < arcRefCount; i++) g.ArcRefs[i] = r.ReadInt32();

            for (int i = 0; i < ringCount; i++)
            {
                g.Rings[i] = new RingInfo
                {
                    firstArcRef = r.ReadInt32(),
                    arcRefCount = r.ReadInt32(),
                    polygon = r.ReadInt32(),
                    isHole = r.ReadBoolean(),
                };
            }

            for (int i = 0; i < polygonCount; i++)
            {
                g.Polygons[i] = new PolygonInfo
                {
                    firstRing = r.ReadInt32(),
                    ringCount = r.ReadInt32(),
                    province = r.ReadInt32(),
                    indexCount = r.ReadInt32(),
                };
            }

            for (int i = 0; i < provinceCount; i++)
            {
                g.Provinces[i] = new ProvinceShape
                {
                    firstPolygon = r.ReadInt32(),
                    polygonCount = r.ReadInt32(),
                };
            }

            for (int i = 0; i < indexCount; i++) g.Triangles[i] = wide ? r.ReadInt32() : r.ReadUInt16();

            g.ComputeDerived();

            // Stored triangle indices count from their polygon's first point.
            foreach (PolygonInfo polygon in g.Polygons)
            {
                int firstPoint = g.Rings[polygon.firstRing].firstPoint;
                for (int i = polygon.firstIndex; i < polygon.firstIndex + polygon.indexCount; i++) g.Triangles[i] += firstPoint;
            }

            return g;
        }
    }
}
