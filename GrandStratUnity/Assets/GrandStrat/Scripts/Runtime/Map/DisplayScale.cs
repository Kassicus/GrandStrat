#if UNITY_EDITOR
using Unity.Scripting.LifecycleManagement;
#endif
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// How big the screen's furniture is drawn: the HUD, and the lines and dots on the map.
    ///
    /// Everything is designed in units. On an ordinary monitor a unit is a pixel; on a high-density
    /// display it is as many pixels as the display puts to a point, so text is the size the rest of
    /// the desktop's is. A view too small for that shrinks only as far as it must to keep a minimum
    /// canvas, and a very large monitor grows the HUD rather than showing ever more of it.
    /// </summary>
    public static class DisplayScale
    {
        /// <summary>The HUD is laid out to work on a canvas at least this many units across...</summary>
        public const float MinCanvasWidth = 1120f;

        /// <summary>...and this many units high.</summary>
        public const float MinCanvasHeight = 630f;

        /// <summary>A canvas taller than this would leave the HUD small in a sea of map, so the HUD grows instead.</summary>
        public const float MaxCanvasHeight = 1440f;

        /// <summary>Below this nothing can be read anyway, so the canvas is allowed to be cut off.</summary>
        public const float MinScale = 0.5f;

        public const float MaxPixelRatio = 4f;

        /// <summary>Screen pixels to the unit for a view of the given size.</summary>
        /// <param name="pixelRatio">How many pixels the display puts to a point: 1 on an ordinary monitor, 2 on most high-density ones.</param>
        public static float For(float widthPixels, float heightPixels, float pixelRatio)
        {
            if (!(widthPixels > 0f) || !(heightPixels > 0f)) return 1f;

            float natural = pixelRatio > 0f ? Mathf.Min(pixelRatio, MaxPixelRatio) : 1f;
            float roomy = heightPixels / MaxCanvasHeight;
            float fit = Mathf.Min(widthPixels / MinCanvasWidth, heightPixels / MinCanvasHeight);
            return Mathf.Max(MinScale, Mathf.Min(Mathf.Max(natural, roomy), fit));
        }

        /// <summary>Pixels to the point, from the dots per inch a player reports for its display.</summary>
        /// <param name="trueDensity">
        /// Whether the figure is the display's real density, as on a Mac, rather than 96 times the
        /// desktop's scaling, as on Windows.
        /// </param>
        public static float PixelRatioFor(float dotsPerInch, bool trueDensity)
        {
            if (!(dotsPerInch > 0f)) return 1f;
            if (trueDensity) return dotsPerInch >= 160f ? 2f : 1f;
            return Mathf.Clamp(dotsPerInch / 96f, 1f, MaxPixelRatio);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Pixels to the point in the Editor's Game view. Only the Editor knows, so it says: see
        /// GameViewDensity. Until it has, an ordinary screen is assumed.
        /// </summary>
        public static float EditorPixelRatio
        {
            get => editorPixelRatio;
            set => editorPixelRatio = value;
        }

        // NoAutoStaticsCleanup: the Editor writes this many times a second, playing or not, so there is nothing to clear.
        [NoAutoStaticsCleanup]
        static float editorPixelRatio;
#endif

        /// <summary>Pixels to the point on the display the game is running on.</summary>
        public static float PixelRatio
        {
            get
            {
#if UNITY_EDITOR
                return EditorPixelRatio > 0f ? Mathf.Min(EditorPixelRatio, MaxPixelRatio) : 1f;
#else
                bool trueDensity = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.IPhonePlayer;
                return PixelRatioFor(Screen.dpi, trueDensity);
#endif
            }
        }
    }
}
