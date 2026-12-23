using System.Collections.Generic;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>The curved line a route between two places is drawn as, in map space.</summary>
    public static class RouteArc
    {
        /// <summary>
        /// Fills a list with the points of a curve from one place to another. It goes the short way
        /// round the map, so its far end may lie beyond the map's edge, where the next copy of the
        /// map shows it. It bows to the north, or to the east when it runs due north or south, the
        /// same whichever way it runs.
        /// </summary>
        /// <param name="segments">How many straight pieces the curve is made of.</param>
        /// <param name="bend">How far the middle of the curve stands off the straight line, as a share of the line's length.</param>
        /// <param name="points">Emptied, then filled. Left empty when the two places are one.</param>
        public static void Build(Vector2 from, Vector2 to, int segments, float bend, List<Vector2> points)
        {
            points.Clear();

            to.x = MapProjection.NearestWrappedX(to.x, from.x);
            Vector2 along = to - from;
            float length = along.magnitude;
            if (length < 1e-4f) return;

            var normal = new Vector2(-along.y, along.x) / length;
            if (normal.y < -1e-6f || (Mathf.Abs(normal.y) <= 1e-6f && normal.x < 0f)) normal = -normal;

            // A quadratic curve: its middle stands half as far off the line as its control point does.
            Vector2 control = (from + to) * 0.5f + normal * (2f * bend * length);
            segments = Mathf.Max(1, segments);
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments, u = 1f - t;
                points.Add(u * u * from + 2f * u * t * control + t * t * to);
            }
        }
    }
}
