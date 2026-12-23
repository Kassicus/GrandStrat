using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GrandStrat.Map
{
    /// <summary>
    /// Turns mouse and keyboard input into map actions.
    ///
    /// Mouse: move to hover, click to select, drag (any button) to pan, scroll to zoom.
    /// Keyboard: WASD or arrow keys pan, + and - zoom, F frames the selection, Escape deselects.
    /// Input over the HUD is left to the HUD.
    ///
    /// While <see cref="Painting"/> is set the left button draws instead: every province it is
    /// dragged across is reported, for the HUD to make a line of. The other buttons still pan.
    ///
    /// From far out the pointer picks whole countries. Once the view is close enough for provinces to
    /// show (see <see cref="MapStyle.provinceViewHeight"/>), it picks single provinces instead.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapInputController : MonoBehaviour
    {
        [SerializeField] WorldMapView map;
        [SerializeField] MapCameraController cameraController;
        [Tooltip("The HUD. The map ignores the pointer while it is over one of the HUD's panels.")]
        [SerializeField] UIDocument hud;

        [Tooltip("How far the pointer may move during a press, in pixels, and still count as a click.")]
        [SerializeField, Min(0f)] float clickTolerance = 5f;
        [Tooltip("Zoom notches per second while + or - is held.")]
        [SerializeField, Min(0.1f)] float keyboardZoomSpeed = 6f;
        [Tooltip("How close the pointer has to be to a city's dot to be over the city, in pixels at 1080p.")]
        [SerializeField, Min(1f)] float cityReach = 9f;
        [Tooltip("While drawing, the pointer's path is looked at this often, in pixels, so a fast drag misses nothing.")]
        [SerializeField, Min(1f)] float paintStep = 6f;

        bool pressed;        // a press that began on the map is in progress
        bool dragging;       // ... and has moved far enough to be a drag
        bool painting;       // ... or is drawing rather than dragging
        bool pressWasLeft;
        Vector2 pressPosition;
        Vector2 paintPosition;      // where the pointer was when the drawing last looked
        int paintedProvince = -1;   // the province last reported

        /// <summary>True while the pointer is over a HUD panel rather than the map.</summary>
        public bool PointerOverHud { get; private set; }

        /// <summary>
        /// Set by the HUD while it has a window open: Escape then closes the window, and the map
        /// leaves the selection alone.
        /// </summary>
        public bool EscapeTaken { get; set; }

        /// <summary>Pointer position in screen pixels, origin bottom-left.</summary>
        public Vector2 PointerPosition { get; private set; }

        /// <summary>
        /// Set while the player is drawing a line on the map. The left button then neither selects
        /// nor moves the map: it reports the provinces it is pressed on and dragged across.
        /// </summary>
        public bool Painting { get; set; }

        /// <summary>True while the left button is held down and drawing.</summary>
        public bool IsPainting => painting;

        /// <summary>
        /// Raised with each province the pointer crosses while drawing, in the order it crosses
        /// them. A province is reported again only after the pointer has been to another.
        /// </summary>
        public event Action<int> Painted;

        /// <summary>Raised when the button is let go, ending one stroke of the drawing.</summary>
        public event Action PaintEnded;

        /// <summary>True when the view is close enough that the pointer picks provinces rather than whole countries.</summary>
        public bool PicksProvinces =>
            map != null && cameraController != null && map.Style != null && map.Style.ShowsProvinces(cameraController.ViewHeight);

        public void Configure(WorldMapView mapView, MapCameraController controller, UIDocument hudDocument)
        {
            map = mapView;
            cameraController = controller;
            hud = hudDocument;
        }

        void Update()
        {
            if (map == null || cameraController == null || !map.IsBuilt) return;

            HandleKeyboard();
            HandleMouse();
        }

        void OnDisable()
        {
            if (dragging && cameraController != null) cameraController.EndDrag();
            if (painting) PaintEnded?.Invoke();
            pressed = dragging = painting = false;
            if (map != null) map.ClearHover();
        }

        void HandleMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 position = mouse.position.ReadValue();
            PointerPosition = position;

            bool onScreen = position.x >= 0f && position.y >= 0f && position.x <= Screen.width && position.y <= Screen.height;
            PointerOverHud = onScreen && IsOverHud(position);
            bool onMap = onScreen && !PointerOverHud;

            bool anyPressedThisFrame = mouse.leftButton.wasPressedThisFrame ||
                                       mouse.rightButton.wasPressedThisFrame ||
                                       mouse.middleButton.wasPressedThisFrame;
            bool anyHeld = mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed;

            if (!pressed && anyPressedThisFrame && onMap)
            {
                pressed = true;
                dragging = false;
                pressWasLeft = mouse.leftButton.wasPressedThisFrame;
                pressPosition = position;

                painting = Painting && pressWasLeft;
                paintPosition = position;
                paintedProvince = -1;
            }

            // Drawing was called off while the button was down.
            if (painting && !Painting) EndPainting();

            if (painting)
            {
                Paint(position);
            }
            else if (pressed && !dragging && (position - pressPosition).sqrMagnitude > clickTolerance * clickTolerance)
            {
                dragging = true;
                cameraController.BeginDrag(pressPosition);
            }

            if (dragging) cameraController.Drag(position);

            if (pressed && !anyHeld)
            {
                if (painting) EndPainting();
                else if (dragging) cameraController.EndDrag();
                else if (pressWasLeft && !Painting) Click(position);

                pressed = dragging = false;
            }

            if (onMap && !dragging)
            {
                float notches = ScrollNotches(mouse.scroll.ReadValue().y);
                if (notches != 0f) cameraController.ZoomAt(position, notches);
            }

            // No hover highlight while dragging, or while the pointer is on the HUD or off screen.
            if (onMap && !dragging)
            {
                int province = Pick(position, out int city);
                if (Painting) map.SetHover(-1, map.PickProvince(cameraController.ScreenToMap(position)), -1);
                else if (PicksProvinces) map.SetHover(-1, province, city);
                else map.SetHover(province >= 0 ? map.Territory.OwnerOf(province) : -1, -1, city);
            }
            else
            {
                map.ClearHover();
            }
        }

        /// <summary>
        /// Finds the province under a screen position. Pointing at a city's dot counts as pointing at
        /// the city's province, so a small province can be reached through its city.
        /// </summary>
        int Pick(Vector2 screenPosition, out int city)
        {
            Vector2 mapPoint = cameraController.ScreenToMap(screenPosition);
            // The dots are drawn larger where the display calls for it, so the reach around them grows to match.
            float dotScale = Mathf.Max(DisplayScale.For(Screen.width, Screen.height, DisplayScale.PixelRatio), 1f);
            float reach = cityReach * dotScale * cameraController.UnitsPerPixel;
            city = map.PickCity(mapPoint, reach, cameraController.ViewHeight);
            return city >= 0 ? map.Data.cities[city].province : map.PickProvince(mapPoint);
        }

        /// <summary>
        /// Reports the provinces between where the pointer last was and where it is now. A drawing
        /// goes by what is under the pointer and nothing else: a city's dot does not stand for its province.
        /// </summary>
        void Paint(Vector2 position)
        {
            Vector2 from = paintPosition;
            int steps = Mathf.Clamp(Mathf.CeilToInt((position - from).magnitude / paintStep), 1, 512);
            for (int i = 1; i <= steps; i++)
            {
                int province = map.PickProvince(cameraController.ScreenToMap(Vector2.Lerp(from, position, i / (float)steps)));
                if (province < 0 || province == paintedProvince) continue;

                paintedProvince = province;
                Painted?.Invoke(province);
            }

            paintPosition = position;
        }

        void EndPainting()
        {
            painting = false;
            paintedProvince = -1;
            PaintEnded?.Invoke();
        }

        void Click(Vector2 screenPosition)
        {
            int province = Pick(screenPosition, out _);
            if (province < 0) map.ClearSelection();
            else if (PicksProvinces) map.SelectProvince(province);
            else map.SelectCountry(map.Territory.OwnerOf(province));
        }

        void HandleKeyboard()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            var direction = new Vector2(
                Axis(keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed, keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed),
                Axis(keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed, keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed));
            cameraController.Pan(direction, Time.unscaledDeltaTime);

            float zoom = Axis(keyboard.equalsKey.isPressed || keyboard.numpadPlusKey.isPressed,
                keyboard.minusKey.isPressed || keyboard.numpadMinusKey.isPressed);
            if (zoom != 0f)
            {
                var screenCentre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                cameraController.ZoomAt(screenCentre, zoom * keyboardZoomSpeed * Time.unscaledDeltaTime);
            }

            if (keyboard.fKey.wasPressedThisFrame) cameraController.FocusSelection();
            if (keyboard.escapeKey.wasPressedThisFrame && !EscapeTaken) map.ClearSelection();
        }

        bool IsOverHud(Vector2 screenPosition)
        {
            if (hud == null) return false;
            VisualElement root = hud.rootVisualElement;
            IPanel panel = root?.panel;
            if (panel == null) return false;

            // Panels measure from the top-left; the Input System measures from the bottom-left.
            var topLeft = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            VisualElement picked = panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, topLeft));
            return picked != null && picked != root && picked != panel.visualTree;
        }

        static float Axis(bool positive, bool negative)
        {
            return (positive ? 1f : 0f) - (negative ? 1f : 0f);
        }

        /// <summary>
        /// Converts a scroll reading to wheel notches. Most platforms report about 1 per notch, older
        /// Windows setups report 120, and trackpads report a stream of small values.
        /// </summary>
        static float ScrollNotches(float scroll)
        {
            if (scroll == 0f) return 0f;
            if (Mathf.Abs(scroll) >= 20f) scroll /= 120f;
            return Mathf.Clamp(scroll, -4f, 4f);
        }
    }
}
