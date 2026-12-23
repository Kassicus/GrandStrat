using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// Where to put the camera so that something on the map shows in the part of the view that
    /// nothing covers. Panels sit over the map, so the middle of the view is often the wrong place.
    ///
    /// The clear part is given as fractions of the view's width and height, from its bottom left.
    /// A size is the camera's orthographic size: half the height of the view, in map units.
    /// </summary>
    public static class MapFraming
    {
        /// <summary>A clear part narrower or shorter than this share of the view is not worth aiming for.</summary>
        public const float MinClearFraction = 0.2f;

        /// <summary>
        /// The clear part, kept inside the view. One too small to aim for, or that makes no sense,
        /// gives the whole view instead: better the middle of the view than a sliver between panels.
        /// </summary>
        public static Rect Usable(Rect clear)
        {
            var whole = new Rect(0f, 0f, 1f, 1f);
            if (float.IsNaN(clear.x) || float.IsNaN(clear.y) || float.IsNaN(clear.width) || float.IsNaN(clear.height)) return whole;

            float xMin = Mathf.Clamp01(clear.xMin), xMax = Mathf.Clamp01(clear.xMax);
            float yMin = Mathf.Clamp01(clear.yMin), yMax = Mathf.Clamp01(clear.yMax);
            if (xMax - xMin < MinClearFraction || yMax - yMin < MinClearFraction) return whole;

            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        /// <summary>The size at which a map-space area fits in the clear part of the view.</summary>
        /// <param name="padding">How much bigger than the area the clear part should be. 1 fits it exactly.</param>
        /// <param name="aspect">The view's width over its height.</param>
        public static float SizeToFit(Rect area, float padding, float aspect, Rect clear)
        {
            clear = Usable(clear);
            float forHeight = area.height * 0.5f * padding / clear.height;
            float forWidth = area.width * 0.5f * padding / (Mathf.Max(0.01f, aspect) * clear.width);
            return Mathf.Max(forHeight, forWidth);
        }

        /// <summary>Where the camera has to be, at a size, for a map point to show in the middle of the clear part.</summary>
        public static Vector2 CenterFor(Vector2 point, float size, float aspect, Rect clear)
        {
            Vector2 middle = Usable(clear).center;
            return new Vector2(
                point.x - (middle.x - 0.5f) * 2f * size * aspect,
                point.y - (middle.y - 0.5f) * 2f * size);
        }
    }
}
