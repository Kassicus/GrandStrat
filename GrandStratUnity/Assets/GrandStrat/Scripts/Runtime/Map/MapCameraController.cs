using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// Moves an orthographic camera over the map: zoom towards a point, drag, pan, and fly to a region.
    ///
    /// The camera wraps around the world horizontally and stops at the map's north and south limits.
    /// This component only moves the camera; <see cref="MapInputController"/> decides when.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public sealed class MapCameraController : MonoBehaviour
    {
        [SerializeField] WorldMapView map;

        [Header("Zoom")]
        [Tooltip("Closest zoom, as the height of the view in degrees of latitude at the equator.")]
        [SerializeField, Min(0.5f)] float minViewHeight = 2.5f;
        [Tooltip("How much one notch of the scroll wheel zooms. 0.15 changes the view height by about 15%.")]
        [SerializeField, Range(0.02f, 0.5f)] float zoomStep = 0.15f;

        [Header("Motion")]
        [Tooltip("How quickly the camera catches up with where it is heading. Higher is snappier.")]
        [SerializeField, Min(1f)] float smoothing = 14f;
        [Tooltip("Keyboard pan speed, in view heights per second.")]
        [SerializeField, Min(0.1f)] float panSpeed = 0.9f;

        Camera cam;
        Vector2 targetCenter;
        float targetSize;

        bool dragging;
        Vector2 dragAnchor; // the map point being held under the pointer

        public Camera Camera => cam != null ? cam : cam = GetComponent<Camera>();

        /// <summary>Map units per screen pixel at the current zoom.</summary>
        public float UnitsPerPixel => Camera.orthographicSize * 2f / Mathf.Max(1, Camera.pixelHeight);

        /// <summary>Height of the view in map units at the current zoom. Smaller is closer.</summary>
        public float ViewHeight => Camera.orthographicSize * 2f;

        public WorldMapView Map
        {
            get => map;
            set => map = value;
        }

        /// <summary>
        /// The part of the view that nothing covers, as fractions of its width and height from the bottom
        /// left. Flying to something puts it in the middle of this part. The HUD keeps it current.
        /// </summary>
        public Rect ClearView { get; set; } = new Rect(0f, 0f, 1f, 1f);

        float MaxSize
        {
            get
            {
                // Never show more than one whole world across, or beyond the map's top and bottom.
                float byWidth = MapProjection.MapWidth / (2f * Mathf.Max(0.01f, Camera.aspect));
                float byHeight = map != null ? (map.ViewMaxY - map.ViewMinY) * 0.5f : 110f;
                return Mathf.Min(byWidth, byHeight);
            }
        }

        float MinSize => Mathf.Min(minViewHeight * 0.5f, MaxSize);

        void OnEnable()
        {
            Camera.orthographic = true;
            targetCenter = transform.position;
            targetSize = Camera.orthographicSize;
            Clamp(ref targetCenter, ref targetSize);
            Apply(targetCenter, targetSize);
        }

        void LateUpdate()
        {
            Vector2 center = transform.position;
            float size = Camera.orthographicSize;

            Clamp(ref targetCenter, ref targetSize);

            if (!dragging)
            {
                // Frame-rate independent easing towards the target.
                float t = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
                center = Vector2.Lerp(center, targetCenter, t);
                size = Mathf.Lerp(size, targetSize, t);
                if (Mathf.Abs(size - targetSize) < targetSize * 1e-4f) size = targetSize;
                Clamp(ref center, ref size);
            }
            else
            {
                center = targetCenter;
                size = targetSize;
            }

            // Keep the camera on the centre copy of the map; the repeats either side cover the edges.
            float wrapped = MapProjection.WrapX(center.x);
            if (wrapped != center.x)
            {
                float shift = wrapped - center.x;
                center.x = wrapped;
                targetCenter.x += shift;
                dragAnchor.x += shift;
            }

            Apply(center, size);
        }

        /// <summary>The map-space point under a screen position (pixels, origin bottom-left).</summary>
        public Vector2 ScreenToMap(Vector2 screenPosition)
        {
            return (Vector2)transform.position + ViewOffset(screenPosition) * Camera.orthographicSize;
        }

        /// <summary>The screen position (pixels, origin bottom-left) of a map-space point, on the nearest repeat of the map.</summary>
        public Vector2 MapToScreen(Vector2 mapPoint)
        {
            Vector2 center = transform.position;
            mapPoint.x = MapProjection.NearestWrappedX(mapPoint.x, center.x);
            Vector2 offset = (mapPoint - center) / Camera.orthographicSize;
            float aspect = Camera.aspect;
            return new Vector2(
                (offset.x / (2f * aspect) + 0.5f) * Camera.pixelWidth,
                (offset.y / 2f + 0.5f) * Camera.pixelHeight);
        }

        /// <summary>Zooms by a number of scroll notches (positive zooms in), keeping the point under the pointer still.</summary>
        public void ZoomAt(Vector2 screenPosition, float notches)
        {
            if (notches == 0f) return;

            Vector2 offset = ViewOffset(screenPosition);
            Vector2 anchor = targetCenter + offset * targetSize;

            targetSize = Mathf.Clamp(targetSize * Mathf.Exp(-notches * zoomStep), MinSize, MaxSize);
            targetCenter = anchor - offset * targetSize;
        }

        /// <summary>Starts dragging the map from a screen position.</summary>
        public void BeginDrag(Vector2 screenPosition)
        {
            dragging = true;
            dragAnchor = ScreenToMap(screenPosition);
            targetCenter = transform.position;
            targetSize = Camera.orthographicSize;
        }

        /// <summary>Moves the map so the point grabbed in <see cref="BeginDrag"/> stays under the pointer.</summary>
        public void Drag(Vector2 screenPosition)
        {
            if (!dragging) return;
            targetCenter = dragAnchor - ViewOffset(screenPosition) * targetSize;
        }

        public void EndDrag()
        {
            dragging = false;
        }

        /// <summary>Pans in a direction (x right, y up, each -1 to 1) for a time step.</summary>
        public void Pan(Vector2 direction, float deltaTime)
        {
            if (direction == Vector2.zero) return;
            targetCenter += Vector2.ClampMagnitude(direction, 1f) * (panSpeed * 2f * targetSize * deltaTime);
        }

        /// <summary>Flies to a map-space rectangle, zooming so it fits in the clear part of the view with some room around it.</summary>
        /// <param name="padding">How much bigger than the rectangle the view should be. 1 fits it exactly.</param>
        public void Focus(Rect area, float padding = 1.6f)
        {
            targetSize = Mathf.Clamp(MapFraming.SizeToFit(area, padding, Camera.aspect, ClearView), MinSize, MaxSize);

            // Head for whichever repeat of the area is closest, so the camera never flies the long way round.
            Vector2 center = MapFraming.CenterFor(area.center, targetSize, Camera.aspect, ClearView);
            center.x = MapProjection.NearestWrappedX(center.x, transform.position.x);
            targetCenter = center;
        }

        /// <summary>Flies to a country, framing the main body of the land it holds now.</summary>
        public void FocusCountry(int country)
        {
            if (map == null || !map.IsBuilt || country < 0 || country >= map.Territory.CountryCount) return;
            if (map.Territory.TryGetFocusBounds(country, out Rect bounds)) Focus(bounds);
        }

        /// <summary>Flies to a province, framing its largest piece.</summary>
        public void FocusProvince(int province)
        {
            if (map == null || !map.IsBuilt || province < 0 || province >= map.Geometry.ProvinceCount) return;
            MapGeometry geometry = map.Geometry;
            ProvinceShape shape = geometry.Provinces[province];
            if (shape.polygonCount == 0) return;

            // Leave more room than for a country, so the neighbours that give a province its context show too.
            Focus(geometry.Polygons[shape.largestPolygon].bounds, 2.4f);
        }

        /// <summary>Flies to whatever is selected: the province if there is one, otherwise the country.</summary>
        public void FocusSelection()
        {
            if (map == null) return;
            if (map.SelectedProvince >= 0) FocusProvince(map.SelectedProvince);
            else FocusCountry(map.SelectedCountry);
        }

        /// <summary>Flies to a map-space point, zooming in to the given view height if the view is wider than that.</summary>
        public void FocusPoint(Vector2 point, float viewHeight)
        {
            targetSize = Mathf.Clamp(Mathf.Min(targetSize, viewHeight * 0.5f), MinSize, MaxSize);
            point = MapFraming.CenterFor(point, targetSize, Camera.aspect, ClearView);
            point.x = MapProjection.NearestWrappedX(point.x, transform.position.x);
            targetCenter = point;
        }

        /// <summary>Jumps straight to a view without animating.</summary>
        public void SnapTo(Vector2 center, float viewHeight)
        {
            targetCenter = center;
            targetSize = viewHeight * 0.5f;
            Clamp(ref targetCenter, ref targetSize);
            Apply(targetCenter, targetSize);
        }

        /// <summary>Offset of a screen position from the middle of the view, in units of the orthographic size.</summary>
        Vector2 ViewOffset(Vector2 screenPosition)
        {
            float width = Mathf.Max(1, Camera.pixelWidth);
            float height = Mathf.Max(1, Camera.pixelHeight);
            return new Vector2(
                (screenPosition.x / width - 0.5f) * 2f * Camera.aspect,
                (screenPosition.y / height - 0.5f) * 2f);
        }

        void Clamp(ref Vector2 center, ref float size)
        {
            size = Mathf.Clamp(size, MinSize, MaxSize);
            if (map == null) return;

            float min = map.ViewMinY + size;
            float max = map.ViewMaxY - size;
            center.y = min <= max ? Mathf.Clamp(center.y, min, max) : (map.ViewMinY + map.ViewMaxY) * 0.5f;
        }

        void Apply(Vector2 center, float size)
        {
            Camera.orthographicSize = size;
            transform.position = new Vector3(center.x, center.y, transform.position.z);
        }
    }
}
