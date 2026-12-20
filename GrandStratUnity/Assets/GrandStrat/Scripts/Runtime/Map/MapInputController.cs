using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GrandStrat.Map
{
    /// <summary>
    /// Turns mouse and keyboard input into map actions.
    ///
    /// Mouse: move to hover, click to select, drag (any button) to pan, scroll to zoom.
    /// Keyboard: WASD or arrow keys pan, + and - zoom, F frames the selected country, Escape deselects.
    /// Input over the HUD is left to the HUD.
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

        bool pressed;        // a press that began on the map is in progress
        bool dragging;       // ... and has moved far enough to be a drag
        bool pressWasLeft;
        Vector2 pressPosition;

        /// <summary>True while the pointer is over a HUD panel rather than the map.</summary>
        public bool PointerOverHud { get; private set; }

        /// <summary>Pointer position in screen pixels, origin bottom-left.</summary>
        public Vector2 PointerPosition { get; private set; }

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
            pressed = dragging = false;
            if (map != null) map.SetHovered(-1);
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
            }

            if (pressed && !dragging && (position - pressPosition).sqrMagnitude > clickTolerance * clickTolerance)
            {
                dragging = true;
                cameraController.BeginDrag(pressPosition);
            }

            if (dragging) cameraController.Drag(position);

            if (pressed && !anyHeld)
            {
                if (dragging) cameraController.EndDrag();
                else if (pressWasLeft) map.Select(map.PickCountry(cameraController.ScreenToMap(position)));

                pressed = dragging = false;
            }

            if (onMap && !dragging)
            {
                float notches = ScrollNotches(mouse.scroll.ReadValue().y);
                if (notches != 0f) cameraController.ZoomAt(position, notches);
            }

            // No hover highlight while dragging, or while the pointer is on the HUD or off screen.
            map.SetHovered(onMap && !dragging ? map.PickCountry(cameraController.ScreenToMap(position)) : -1);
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

            if (keyboard.fKey.wasPressedThisFrame && map.SelectedCountry >= 0) cameraController.FocusCountry(map.SelectedCountry);
            if (keyboard.escapeKey.wasPressedThisFrame) map.ClearSelection();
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
