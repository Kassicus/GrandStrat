using UnityEngine;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    /// <summary>
    /// A thin bar that fills from the left. Its track is its background colour and its fill is its
    /// text colour, so both are set in the stylesheet.
    /// </summary>
    public sealed class Gauge : VisualElement
    {
        float value;

        public Gauge()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("gauge");
            generateVisualContent += Draw;
        }

        /// <summary>How full the bar is, from 0 to 1.</summary>
        public float Value
        {
            get => value;
            set
            {
                float clamped = float.IsNaN(value) ? 0f : Mathf.Clamp01(value);
                if (Mathf.Approximately(clamped, this.value)) return;

                this.value = clamped;
                MarkDirtyRepaint();
            }
        }

        void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            float width = rect.width * value;
            if (width < 0.5f || rect.height < 0.5f) return;

            Painter2D painter = context.painter2D;
            painter.fillColor = resolvedStyle.color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
            painter.LineTo(new Vector2(rect.xMin + width, rect.yMin));
            painter.LineTo(new Vector2(rect.xMin + width, rect.yMax));
            painter.LineTo(new Vector2(rect.xMin, rect.yMax));
            painter.ClosePath();
            painter.Fill();
        }
    }
}
