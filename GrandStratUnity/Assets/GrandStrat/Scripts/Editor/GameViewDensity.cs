using System;
using System.Reflection;
using GrandStrat.Map;
using UnityEditor;
using UnityEngine;

namespace GrandStrat.EditorTools
{
    /// <summary>
    /// Tells the game how densely the Game view draws, which only the Editor knows.
    ///
    /// On a high-density screen, a Game view set to an aspect ratio draws at the screen's own density,
    /// unless Low Resolution Aspect Ratios is ticked. Then it draws one pixel to the point and shows each
    /// at twice the size. A Mac's Game view starts out that way. The game sizes its text by the density
    /// it is told, so getting this wrong draws the whole HUD at half or double size.
    /// </summary>
    public static class GameViewDensity
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // GameViewSizeType.FixedResolution: the view is set to so many pixels, not to a shape.
        const int FixedResolution = 1;

        /// <summary>
        /// How many pixels the Game view draws to each point of the screen. A view set to a fixed
        /// resolution stands in for a monitor of that size, however dense the Editor's own screen is.
        /// </summary>
        public static float RatioFor(float editorPixelsPerPoint, bool fixedResolution, bool lowResolution)
        {
            if (fixedResolution || lowResolution || !(editorPixelsPerPoint > 1f)) return 1f;

            return Mathf.Min(editorPixelsPerPoint, DisplayScale.MaxPixelRatio);
        }

        /// <summary>
        /// Whether the Game view's settings are where this version of the Editor keeps them. They are
        /// not public, so a new version of Unity may move them. The game then assumes an ordinary screen.
        /// </summary>
        public static bool CanRead => Find(out _, out _, out _, out _);

        [InitializeOnLoadMethod]
        static void Watch()
        {
            // The setting is a tick box that can change at any moment, and there is no event for it.
            EditorApplication.update += Report;
            Report();
        }

        static void Report()
        {
            DisplayScale.EditorPixelRatio = Read(out bool fixedResolution, out bool lowResolution)
                ? RatioFor(EditorGUIUtility.pixelsPerPoint, fixedResolution, lowResolution)
                : 1f;
        }

        /// <summary>Reads the settings of the Game view the game is shown in. False when there is none, or it is not a Game view.</summary>
        static bool Read(out bool fixedResolution, out bool lowResolution)
        {
            fixedResolution = lowResolution = false;
            if (!Find(out MethodInfo mainView, out PropertyInfo lowResolutionSetting, out PropertyInfo size, out PropertyInfo sizeType)) return false;

            try
            {
                // The Simulator window can show the game too. It has neither setting.
                object view = mainView.Invoke(null, null);
                if (view == null || !lowResolutionSetting.DeclaringType.IsInstanceOfType(view)) return false;

                object current = size.GetValue(view);
                if (current == null) return false;

                lowResolution = (bool)lowResolutionSetting.GetValue(view);
                fixedResolution = Convert.ToInt32(sizeType.GetValue(current)) == FixedResolution;
                return true;
            }
            catch (Exception exception) when (exception is TargetInvocationException || exception is InvalidCastException || exception is ArgumentException)
            {
                return false;
            }
        }

        static bool Find(out MethodInfo mainView, out PropertyInfo lowResolution, out PropertyInfo size, out PropertyInfo sizeType)
        {
            Assembly editor = typeof(EditorWindow).Assembly;
            Type gameView = editor.GetType("UnityEditor.GameView");

            mainView = editor.GetType("UnityEditor.PlayModeView")?.GetMethod("GetMainPlayModeView", Members, null, Type.EmptyTypes, null);
            lowResolution = gameView?.GetProperty("lowResolutionForAspectRatios", Members);
            size = gameView?.GetProperty("currentGameViewSize", Members);
            sizeType = size?.PropertyType.GetProperty("sizeType", Members);

            return mainView != null && lowResolution != null && lowResolution.PropertyType == typeof(bool) && sizeType != null && sizeType.PropertyType.IsEnum;
        }
    }
}
