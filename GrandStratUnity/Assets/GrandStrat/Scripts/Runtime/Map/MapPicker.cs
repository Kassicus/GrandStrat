using System.Collections.Generic;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>Finds which province a map-space point falls in.</summary>
    public static class MapPicker
    {
        /// <summary>
        /// Returns the index of the province containing <paramref name="point"/>, or -1 for open water.
        /// The point may be on any horizontal repeat of the map.
        /// </summary>
        public static int PickProvince(MapGeometry geometry, Vector2 point)
        {
            if (geometry == null) return -1;

            point.x = MapProjection.WrapX(point.x);

            ProvinceShape[] provinces = geometry.Provinces;
            for (int v = 0; v < provinces.Length; v++)
            {
                if (!Contains(provinces[v].bounds, point)) continue;

                int end = provinces[v].firstPolygon + provinces[v].polygonCount;
                for (int p = provinces[v].firstPolygon; p < end; p++)
                {
                    if (PolygonContains(geometry, p, point)) return v;
                }
            }

            return -1;
        }

        /// <summary>Whether a polygon (its outer ring minus its holes) contains a map-space point.</summary>
        public static bool PolygonContains(MapGeometry geometry, int polygonIndex, Vector2 point)
        {
            PolygonInfo polygon = geometry.Polygons[polygonIndex];
            if (!Contains(polygon.bounds, point)) return false;

            // Even-odd rule across every ring: crossing a hole's edge flips the result back to outside.
            bool inside = false;
            Vector2[] points = geometry.Points;
            for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
            {
                RingInfo ring = geometry.Rings[r];
                int end = ring.firstPoint + ring.pointCount;
                for (int i = ring.firstPoint, j = end - 1; i < end; j = i, i++)
                {
                    Vector2 a = points[i];
                    Vector2 b = points[j];
                    if ((a.y > point.y) != (b.y > point.y) &&
                        point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    {
                        inside = !inside;
                    }
                }
            }

            return inside;
        }

        /// <summary>Whether any of a province's polygons contains a map-space point.</summary>
        public static bool ProvinceContains(MapGeometry geometry, int province, Vector2 point)
        {
            ProvinceShape shape = geometry.Provinces[province];
            for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
            {
                if (PolygonContains(geometry, p, point)) return true;
            }

            return false;
        }

        /// <summary>
        /// Finds a stretch of a polygon's interior along the horizontal line at <paramref name="y"/>:
        /// the stretch containing <paramref name="preferX"/> if there is one, otherwise the widest.
        /// Returns false when the line misses the polygon.
        /// </summary>
        /// <param name="crossings">Scratch list, so repeated calls don't allocate.</param>
        public static bool TryGetRowSpan(
            MapGeometry geometry, int polygonIndex, float y, float preferX, List<float> crossings, out float left, out float right)
        {
            left = right = 0f;
            PolygonInfo polygon = geometry.Polygons[polygonIndex];
            if (y < polygon.bounds.yMin || y > polygon.bounds.yMax) return false;

            crossings.Clear();
            Vector2[] points = geometry.Points;
            for (int r = polygon.firstRing; r < polygon.firstRing + polygon.ringCount; r++)
            {
                RingInfo ring = geometry.Rings[r];
                int end = ring.firstPoint + ring.pointCount;
                for (int i = ring.firstPoint, j = end - 1; i < end; j = i, i++)
                {
                    Vector2 a = points[i];
                    Vector2 b = points[j];
                    if ((a.y > y) != (b.y > y)) crossings.Add((b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x);
                }
            }

            return SelectSpan(crossings, preferX, out left, out right);
        }

        /// <summary>
        /// Given where a horizontal line crosses a shape's outline, picks the inside stretch that
        /// contains <paramref name="preferX"/>, or the widest one. Sorts <paramref name="crossings"/>.
        /// </summary>
        public static bool SelectSpan(List<float> crossings, float preferX, out float left, out float right)
        {
            left = right = 0f;
            if (crossings.Count < 2) return false;
            crossings.Sort();

            // Crossings pair up into inside stretches: 0-1, 2-3, ...
            float widest = -1f;
            for (int i = 0; i + 1 < crossings.Count; i += 2)
            {
                float from = crossings[i];
                float to = crossings[i + 1];
                if (preferX >= from && preferX <= to)
                {
                    left = from;
                    right = to;
                    return true;
                }

                if (to - from > widest)
                {
                    widest = to - from;
                    left = from;
                    right = to;
                }
            }

            return widest > 0f;
        }

        static bool Contains(Rect rect, Vector2 point)
        {
            return point.x >= rect.xMin && point.x <= rect.xMax && point.y >= rect.yMin && point.y <= rect.yMax;
        }
    }
}
