using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>What a polygon edge represents, which decides how (and whether) it is drawn.</summary>
    public enum EdgeKind : byte
    {
        /// <summary>Edge between land and water.</summary>
        Coast = 0,

        /// <summary>Land border shared with another country. Stored on one of the two countries.</summary>
        Border = 1,

        /// <summary>Artificial edge where a polygon was cut at the antimeridian or a pole. Never drawn.</summary>
        Seam = 2,

        /// <summary>The second country's copy of a shared land border. Skipped when drawing all borders at once.</summary>
        BorderDuplicate = 3,
    }

    public struct RingInfo
    {
        public int firstPoint;
        public int pointCount;
        public int polygon;
        public bool isHole;
    }

    public struct PolygonInfo
    {
        public int firstRing;
        public int ringCount;
        public int country;

        // Derived on load.
        public Rect bounds;
        public float area;
    }

    public struct CountryShape
    {
        public int firstPolygon;
        public int polygonCount;
        public int firstPoint;
        public int pointCount;
        public int firstIndex;
        public int indexCount;

        // Derived on load.
        public Rect bounds;
        public int largestPolygon;
    }

    /// <summary>
    /// The shapes of every country: ring points, how they group into polygons and countries, and a
    /// triangulation of each polygon. Points are stored as longitude/latitude and projected on load.
    ///
    /// Layout: points are grouped by ring, rings by polygon (outer ring first, then holes), polygons
    /// by country. Countries are in the same order as <see cref="WorldMapData.countries"/>.
    /// </summary>
    public sealed class MapGeometry
    {
        const uint Magic = 0x474D5347; // "GSMG"
        public const int FormatVersion = 1;

        /// <summary>Ring points as (longitude, latitude) in degrees.</summary>
        public Vector2[] LonLat;

        /// <summary>Ring points in map space. Same indexing as <see cref="LonLat"/>.</summary>
        public Vector2[] Points;

        /// <summary>For each point, the <see cref="EdgeKind"/> of the edge from it to the next point of its ring.</summary>
        public byte[] EdgeKinds;

        public RingInfo[] Rings;
        public PolygonInfo[] Polygons;
        public CountryShape[] Countries;

        /// <summary>Triangle list indexing into <see cref="Points"/>.</summary>
        public int[] Triangles;

        /// <summary>Bounds of all points in map space.</summary>
        public Rect Bounds { get; private set; }

        public int CountryCount => Countries.Length;

        /// <summary>Index of the point that follows <paramref name="pointIndex"/> in its ring.</summary>
        public static int NextInRing(in RingInfo ring, int pointIndex)
        {
            int next = pointIndex + 1;
            return next == ring.firstPoint + ring.pointCount ? ring.firstPoint : next;
        }

        /// <summary>Projects the points and computes bounds. Call after filling the stored arrays.</summary>
        public void ComputeDerived()
        {
            Points = new Vector2[LonLat.Length];
            for (int i = 0; i < LonLat.Length; i++) Points[i] = MapProjection.Project(LonLat[i]);

            float allMinX = float.MaxValue, allMinY = float.MaxValue, allMaxX = float.MinValue, allMaxY = float.MinValue;

            for (int p = 0; p < Polygons.Length; p++)
            {
                ref PolygonInfo polygon = ref Polygons[p];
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

            for (int c = 0; c < Countries.Length; c++)
            {
                ref CountryShape country = ref Countries[c];
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                float largestArea = -1f;
                country.largestPolygon = country.firstPolygon;
                for (int p = country.firstPolygon; p < country.firstPolygon + country.polygonCount; p++)
                {
                    Rect b = Polygons[p].bounds;
                    if (b.xMin < minX) minX = b.xMin;
                    if (b.yMin < minY) minY = b.yMin;
                    if (b.xMax > maxX) maxX = b.xMax;
                    if (b.yMax > maxY) maxY = b.yMax;
                    if (Polygons[p].area > largestArea)
                    {
                        largestArea = Polygons[p].area;
                        country.largestPolygon = p;
                    }
                }

                country.bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
                if (minX < allMinX) allMinX = minX;
                if (minY < allMinY) allMinY = minY;
                if (maxX > allMaxX) allMaxX = maxX;
                if (maxY > allMaxY) allMaxY = maxY;
            }

            Bounds = Countries.Length > 0 ? Rect.MinMaxRect(allMinX, allMinY, allMaxX, allMaxY) : default;
        }

        public byte[] ToBytes()
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(FormatVersion);
                w.Write(LonLat.Length);
                w.Write(Rings.Length);
                w.Write(Polygons.Length);
                w.Write(Countries.Length);
                w.Write(Triangles.Length);

                for (int i = 0; i < LonLat.Length; i++)
                {
                    w.Write(LonLat[i].x);
                    w.Write(LonLat[i].y);
                }

                w.Write(EdgeKinds);

                foreach (RingInfo r in Rings)
                {
                    w.Write(r.firstPoint);
                    w.Write(r.pointCount);
                    w.Write(r.polygon);
                    w.Write(r.isHole);
                }

                foreach (PolygonInfo p in Polygons)
                {
                    w.Write(p.firstRing);
                    w.Write(p.ringCount);
                    w.Write(p.country);
                }

                foreach (CountryShape c in Countries)
                {
                    w.Write(c.firstPolygon);
                    w.Write(c.polygonCount);
                    w.Write(c.firstPoint);
                    w.Write(c.pointCount);
                    w.Write(c.firstIndex);
                    w.Write(c.indexCount);
                }

                for (int i = 0; i < Triangles.Length; i++) w.Write(Triangles[i]);
            }

            return stream.ToArray();
        }

        public static MapGeometry FromBytes(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));

            using var stream = new MemoryStream(bytes, false);
            using var r = new BinaryReader(stream, Encoding.UTF8);

            if (r.ReadUInt32() != Magic) throw new InvalidDataException("Not a GrandStrat map geometry file.");
            int version = r.ReadInt32();
            if (version != FormatVersion)
            {
                throw new InvalidDataException(
                    $"Map geometry is format version {version}, but this build reads version {FormatVersion}. Rebuild the map data.");
            }

            int pointCount = r.ReadInt32();
            int ringCount = r.ReadInt32();
            int polygonCount = r.ReadInt32();
            int countryCount = r.ReadInt32();
            int indexCount = r.ReadInt32();

            var g = new MapGeometry
            {
                LonLat = new Vector2[pointCount],
                Rings = new RingInfo[ringCount],
                Polygons = new PolygonInfo[polygonCount],
                Countries = new CountryShape[countryCount],
                Triangles = new int[indexCount],
            };

            for (int i = 0; i < pointCount; i++)
            {
                float x = r.ReadSingle();
                float y = r.ReadSingle();
                g.LonLat[i] = new Vector2(x, y);
            }

            g.EdgeKinds = r.ReadBytes(pointCount);
            if (g.EdgeKinds.Length != pointCount) throw new EndOfStreamException("Map geometry is truncated.");

            for (int i = 0; i < ringCount; i++)
            {
                g.Rings[i] = new RingInfo
                {
                    firstPoint = r.ReadInt32(),
                    pointCount = r.ReadInt32(),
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
                    country = r.ReadInt32(),
                };
            }

            for (int i = 0; i < countryCount; i++)
            {
                g.Countries[i] = new CountryShape
                {
                    firstPolygon = r.ReadInt32(),
                    polygonCount = r.ReadInt32(),
                    firstPoint = r.ReadInt32(),
                    pointCount = r.ReadInt32(),
                    firstIndex = r.ReadInt32(),
                    indexCount = r.ReadInt32(),
                };
            }

            for (int i = 0; i < indexCount; i++) g.Triangles[i] = r.ReadInt32();

            g.ComputeDerived();
            return g;
        }
    }
}
