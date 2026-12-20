using System;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// Converts between geographic coordinates (longitude, latitude in degrees) and map space.
    ///
    /// The map uses the Miller cylindrical projection: a rectangular map that wraps horizontally,
    /// keeps country shapes familiar, and exaggerates the poles far less than Mercator.
    /// Map space is measured in degrees at the equator, so x equals longitude.
    /// </summary>
    public static class MapProjection
    {
        /// <summary>Width of the whole map in map units. The map repeats every MapWidth units of x.</summary>
        public const float MapWidth = 360f;

        public const float MinX = -180f;
        public const float MaxX = 180f;

        const double Deg2Rad = Math.PI / 180.0;
        const double Rad2Deg = 180.0 / Math.PI;

        public static Vector2 Project(Vector2 lonLat)
        {
            return Project(lonLat.x, lonLat.y);
        }

        public static Vector2 Project(float longitude, float latitude)
        {
            double phi = Math.Max(-90.0, Math.Min(90.0, latitude)) * Deg2Rad;
            double y = 1.25 * Math.Log(Math.Tan(Math.PI / 4.0 + 0.4 * phi));
            return new Vector2(longitude, (float)(y * Rad2Deg));
        }

        /// <summary>Converts a map-space point back to (longitude, latitude) in degrees.</summary>
        public static Vector2 Unproject(Vector2 point)
        {
            double y = point.y * Deg2Rad;
            double phi = 2.5 * (Math.Atan(Math.Exp(0.8 * y)) - Math.PI / 4.0);
            return new Vector2(WrapX(point.x), (float)(phi * Rad2Deg));
        }

        /// <summary>Wraps an x coordinate into the primary copy of the map, [-180, 180).</summary>
        public static float WrapX(float x)
        {
            x = (x - MinX) % MapWidth;
            if (x < 0f) x += MapWidth;
            return x + MinX;
        }

        /// <summary>
        /// Returns the copy of <paramref name="x"/> (shifted by whole map widths) that lies closest to
        /// <paramref name="reference"/>. Use it to place something on whichever repeat of the map is in view.
        /// </summary>
        public static float NearestWrappedX(float x, float reference)
        {
            return x + MapWidth * Mathf.Round((reference - x) / MapWidth);
        }
    }
}
