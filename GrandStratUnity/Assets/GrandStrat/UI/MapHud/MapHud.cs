using System;
using System.Collections.Generic;
using GrandStrat.Map;
using UnityEngine;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    /// <summary>
    /// The map screen's HUD: the panel describing the selected country, the tooltip for the hovered
    /// one, the names drawn over the map, and the marker on the selected country's capital.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(100)] // after the camera has moved, so labels don't trail a frame behind it
    [DisallowMultipleComponent]
    public sealed class MapHud : MonoBehaviour
    {
        const string HiddenClass = "hidden";
        const string SelectedLabelClass = "country-label--selected";

        [SerializeField] WorldMapView map;
        [SerializeField] MapCameraController cameraController;
        [SerializeField] MapInputController input;

        [Header("Country names")]
        [Tooltip("Names that would have to be drawn smaller than this are left out.")]
        [SerializeField, Min(4f)] float minLabelSize = 10f;
        [SerializeField, Min(4f)] float maxLabelSize = 30f;
        [Tooltip("Once the view is this close (map pixels per degree), countries too small to fit their name get a small one anyway.")]
        [SerializeField, Min(1f)] float smallCountryZoom = 48f;

        UIDocument document;
        VisualElement root;

        VisualElement labelLayer, capitalMarker, titleBlock, statusBar, infoPanel, swatch, neighborList;
        Label capitalMarkerLabel, titleSummary, coordinates, tooltip;
        Label countryName, countryFormalName, countryStatus;
        Label populationValue, populationNote, gdpValue, gdpNote, gdpPerPersonValue, areaValue;
        Label capitalValue, regionValue, densityValue, incomeValue, economyValue, codeValue;
        Label neighborsTitle, neighborsNone;

        struct CountryLabel
        {
            public VisualElement anchor;
            public Label label;
            public Vector2 mapPoint;   // where the name goes, in map space
            public float fitSize;      // the largest font size that keeps the name on land, in map units
            public float widthEm;      // estimated text width at a font size of 1
            public float size;         // current font size, or 0 when hidden
        }

        CountryLabel[] labels = Array.Empty<CountryLabel>();
        int[] labelOrder = Array.Empty<int>(); // biggest landmass first, so big countries win label space
        MapGeometry labelsGeometry;
        readonly List<Rect> placedLabels = new List<Rect>();
        Rect capitalMarkerRect; // where the capital's marker is, in panel space; empty when it's hidden

        Vector3 lastView;       // camera x, y, size
        Vector2 lastScreen;
        bool layoutDirty = true;
        int shownCountry = -1;
        int labelledSelection = -1;

        public void Configure(WorldMapView mapView, MapCameraController controller, MapInputController inputController)
        {
            map = mapView;
            cameraController = controller;
            input = inputController;
        }

        void OnEnable()
        {
            document = GetComponent<UIDocument>();
            if (map != null) map.SelectionChanged += OnSelectionChanged;
        }

        void OnDisable()
        {
            if (map != null) map.SelectionChanged -= OnSelectionChanged;
            root = null;
        }

        void OnSelectionChanged(int country)
        {
            if (root != null) ShowCountry(country);
        }

        void LateUpdate()
        {
            if (!EnsureBound() || map == null || cameraController == null) return;

            if (!map.IsBuilt)
            {
                ClearLabels();
                return;
            }

            if (labelsGeometry != map.Geometry) BuildLabels();
            if (shownCountry != map.SelectedCountry) ShowCountry(map.SelectedCountry);

            Vector2 cameraPosition = cameraController.transform.position;
            var view = new Vector3(cameraPosition.x, cameraPosition.y, cameraController.Camera.orthographicSize);
            var screen = new Vector2(Screen.width, Screen.height);
            if (layoutDirty || view != lastView || screen != lastScreen)
            {
                lastView = view;
                lastScreen = screen;
                layoutDirty = false;
                PlaceCapitalMarker();
                LayoutLabels();
            }

            UpdatePointerReadouts();
        }

        // ---- Binding --------------------------------------------------------------------------------

        /// <summary>Finds the HUD's elements. Returns false until the document has built its panel.</summary>
        bool EnsureBound()
        {
            if (root != null && root.panel != null) return true;

            root = document != null ? document.rootVisualElement : null;
            if (root == null || root.panel == null || root.Q("hud") == null)
            {
                root = null;
                return false;
            }

            root.pickingMode = PickingMode.Ignore;

            labelLayer = root.Q("labelLayer");
            capitalMarker = root.Q("capitalMarker");
            capitalMarkerLabel = root.Q<Label>("capitalMarkerLabel");
            titleBlock = root.Q("titleBlock");
            statusBar = root.Q("statusBar");
            titleSummary = root.Q<Label>("titleSummary");
            coordinates = root.Q<Label>("coordinates");
            tooltip = root.Q<Label>("tooltip");

            infoPanel = root.Q("infoPanel");
            swatch = root.Q("countrySwatch");
            countryName = root.Q<Label>("countryName");
            countryFormalName = root.Q<Label>("countryFormalName");
            countryStatus = root.Q<Label>("countryStatus");
            populationValue = root.Q<Label>("populationValue");
            populationNote = root.Q<Label>("populationNote");
            gdpValue = root.Q<Label>("gdpValue");
            gdpNote = root.Q<Label>("gdpNote");
            gdpPerPersonValue = root.Q<Label>("gdpPerPersonValue");
            areaValue = root.Q<Label>("areaValue");
            capitalValue = root.Q<Label>("capitalValue");
            regionValue = root.Q<Label>("regionValue");
            densityValue = root.Q<Label>("densityValue");
            incomeValue = root.Q<Label>("incomeValue");
            economyValue = root.Q<Label>("economyValue");
            codeValue = root.Q<Label>("codeValue");
            neighborsTitle = root.Q<Label>("neighborsTitle");
            neighborList = root.Q("neighborList");
            neighborsNone = root.Q<Label>("neighborsNone");

            Button locate = root.Q<Button>("locateButton");
            locate.focusable = false;
            locate.clicked += () => cameraController.FocusCountry(map.SelectedCountry);

            Button close = root.Q<Button>("closeButton");
            close.focusable = false;
            close.clicked += () => map.ClearSelection();

            capitalMarker.usageHints = UsageHints.DynamicTransform;
            tooltip.usageHints = UsageHints.DynamicTransform;

            // Country names keep clear of these, so they have to be laid out again when one changes size.
            foreach (VisualElement furniture in new[] { titleBlock, statusBar, infoPanel, capitalMarker })
            {
                furniture.RegisterCallback<GeometryChangedEvent>(_ => layoutDirty = true);
            }

            // The elements are new, so everything shown in them has to be filled in again.
            labelsGeometry = null;
            shownCountry = -1;
            labelledSelection = -1;
            layoutDirty = true;
            return true;
        }

        // ---- Country panel --------------------------------------------------------------------------

        void ShowCountry(int index)
        {
            shownCountry = index;
            layoutDirty = true;

            if (labelledSelection >= 0 && labelledSelection < labels.Length)
            {
                labels[labelledSelection].label.RemoveFromClassList(SelectedLabelClass);
            }

            labelledSelection = index >= 0 && index < labels.Length ? index : -1;
            if (labelledSelection >= 0) labels[labelledSelection].label.AddToClassList(SelectedLabelClass);

            bool show = index >= 0 && map.Data != null && index < map.Data.Count;
            infoPanel.EnableInClassList(HiddenClass, !show);
            if (!show) return;

            WorldMapData data = map.Data;
            CountryDefinition country = data[index];

            swatch.style.backgroundColor = map.Style.CountryColor(country);
            countryName.text = string.IsNullOrEmpty(country.longName) ? country.name : country.longName;

            bool hasFormalName = !string.IsNullOrEmpty(country.formalName) && country.formalName != countryName.text;
            countryFormalName.text = hasFormalName ? country.formalName : string.Empty;
            countryFormalName.EnableInClassList(HiddenClass, !hasFormalName);

            countryStatus.text = CountryFormat.Status(country).ToUpperInvariant();

            populationValue.text = CountryFormat.Population(country.population);
            populationNote.text = country.population > 0
                ? $"{CountryFormat.Number(country.population)} in {country.populationYear}"
                : string.Empty;

            gdpValue.text = CountryFormat.Dollars(country.gdpMillionsUsd * 1e6);
            gdpNote.text = country.gdpMillionsUsd > 0 ? $"{country.gdpYear} estimate" : string.Empty;
            gdpPerPersonValue.text = CountryFormat.Dollars(Math.Round(country.GdpPerCapitaUsd));
            areaValue.text = CountryFormat.Area(country.areaKm2);

            capitalValue.text = OrMissing(country.capital);
            regionValue.text = Region(country);
            densityValue.text = CountryFormat.Density(country.PopulationDensity);
            incomeValue.text = OrMissing(country.incomeGroup);
            economyValue.text = OrMissing(country.economy);
            codeValue.text = Codes(country);

            neighborList.Clear();
            var neighbors = new List<int>(country.neighbors.Count);
            foreach (string id in country.neighbors)
            {
                int neighbor = data.IndexOf(id);
                if (neighbor >= 0) neighbors.Add(neighbor);
            }

            neighbors.Sort((a, b) => string.CompareOrdinal(data[a].name, data[b].name));
            foreach (int neighbor in neighbors)
            {
                int target = neighbor;
                var chip = new Button(() => SelectAndShow(target)) { text = data[target].name, focusable = false };
                chip.AddToClassList("chip");
                neighborList.Add(chip);
            }

            neighborsTitle.text = neighbors.Count > 0 ? $"BORDERS  ·  {neighbors.Count}" : "BORDERS";
            neighborsNone.EnableInClassList(HiddenClass, neighbors.Count > 0);
        }

        void SelectAndShow(int country)
        {
            map.Select(country);
            cameraController.FocusCountry(country);
        }

        static string Region(CountryDefinition country)
        {
            if (string.IsNullOrEmpty(country.subregion)) return OrMissing(country.continent);
            if (string.IsNullOrEmpty(country.continent) ||
                country.subregion.IndexOf(country.continent, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return country.subregion;
            }

            return $"{country.subregion}, {country.continent}";
        }

        static string Codes(CountryDefinition country)
        {
            bool hasIso2 = !string.IsNullOrEmpty(country.iso2);
            bool hasIso3 = !string.IsNullOrEmpty(country.iso3);
            if (hasIso2 && hasIso3) return $"{country.iso2}  ·  {country.iso3}";
            if (hasIso3) return country.iso3;
            if (hasIso2) return country.iso2;
            return country.id;
        }

        static string OrMissing(string value)
        {
            return string.IsNullOrEmpty(value) ? CountryFormat.Missing : value;
        }

        // ---- Names on the map -----------------------------------------------------------------------

        void BuildLabels()
        {
            ClearLabels();

            WorldMapData data = map.Data;
            MapGeometry geometry = map.Geometry;
            labelsGeometry = geometry;

            int count = data.Count;
            labels = new CountryLabel[count];
            labelOrder = new int[count];
            var areas = new float[count];

            var crossings = new List<float>(64);
            for (int i = 0; i < count; i++)
            {
                CountryDefinition country = data[i];

                var anchor = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                anchor.AddToClassList("country-label-anchor");
                var label = new Label(country.name) { pickingMode = PickingMode.Ignore, visible = false };
                label.AddToClassList("country-label");
                anchor.Add(label);
                labelLayer.Add(anchor);

                float widthEm = EstimateWidthEm(country.name);
                int landmass = FindLabelLandmass(geometry, i, MapProjection.Project(country.labelLonLat), out Vector2 point);
                float fitSize = MeasureFit(geometry, landmass, widthEm, crossings, ref point);

                labels[i] = new CountryLabel
                {
                    anchor = anchor,
                    label = label,
                    widthEm = widthEm,
                    fitSize = fitSize,
                    mapPoint = point,
                };
                labelOrder[i] = i;
                areas[i] = geometry.Polygons[landmass].area;
            }

            Array.Sort(labelOrder, (a, b) => areas[b].CompareTo(areas[a]));

            titleSummary.text = $"World map  ·  {count} countries and territories";
            labelledSelection = -1;
            shownCountry = -1;
            layoutDirty = true;
        }

        /// <summary>
        /// Picks the piece of a country its name goes on: the one under Natural Earth's hand-placed
        /// label point, or the largest when that point is at sea.
        /// </summary>
        static int FindLabelLandmass(MapGeometry geometry, int country, Vector2 labelPoint, out Vector2 point)
        {
            CountryShape shape = geometry.Countries[country];
            for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
            {
                if (MapPicker.PolygonContains(geometry, p, labelPoint))
                {
                    point = labelPoint;
                    return p;
                }
            }

            point = geometry.Polygons[shape.largestPolygon].bounds.center;
            return shape.largestPolygon;
        }

        /// <summary>
        /// Finds the largest font size, in map units, at which a name centred near a point stays on
        /// land, and moves the point sideways to the middle of the land it found.
        ///
        /// The name has to fit across the rows at its top and bottom as well as its middle, so it stays
        /// inside a country that narrows or is cut into by the sea.
        /// </summary>
        static float MeasureFit(MapGeometry geometry, int landmass, float widthEm, List<float> crossings, ref Vector2 point)
        {
            const float widthUse = 0.9f;   // how much of the available width a name may fill
            const float halfLine = 0.55f;  // half the height of a line of text, as a multiple of its font size

            Rect bounds = geometry.Polygons[landmass].bounds;
            float tallest = bounds.height * 0.5f;

            if (!MapPicker.TryGetRowSpan(geometry, landmass, point.y, point.x, crossings, out float left, out float right))
            {
                return Mathf.Min(bounds.width * widthUse / widthEm, tallest);
            }

            float middle = (left + right) * 0.5f;
            float size = Mathf.Min((right - left) * widthUse / widthEm, tallest);

            // Try the biggest size first and shrink until the rows above and below are wide enough too.
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float fitLeft = left;
                float fitRight = right;
                bool onLand = true;
                for (int row = -1; row <= 1 && onLand; row += 2)
                {
                    onLand = MapPicker.TryGetRowSpan(geometry, landmass, point.y + row * size * halfLine, middle, crossings,
                                 out float rowLeft, out float rowRight)
                             && middle >= rowLeft && middle <= rowRight;
                    fitLeft = Mathf.Max(fitLeft, rowLeft);
                    fitRight = Mathf.Min(fitRight, rowRight);
                }

                if (onLand && (fitRight - fitLeft) * widthUse / widthEm >= size)
                {
                    point.x = (fitLeft + fitRight) * 0.5f;
                    return size;
                }

                size *= 0.8f;
            }

            point.x = middle;
            return size;
        }

        void ClearLabels()
        {
            if (labels.Length == 0 && labelsGeometry == null) return;
            if (labelLayer != null) labelLayer.Clear();
            labels = Array.Empty<CountryLabel>();
            labelOrder = Array.Empty<int>();
            labelsGeometry = null;
            labelledSelection = -1;
        }

        void LayoutLabels()
        {
            IPanel panel = root.panel;
            float screenHeight = Screen.height;

            // Panel pixels per screen pixel, then per map unit.
            float panelScale = RuntimePanelUtils.ScreenToPanel(panel, Vector2.right).x - RuntimePanelUtils.ScreenToPanel(panel, Vector2.zero).x;
            float pixelsPerUnit = panelScale / cameraController.UnitsPerPixel;
            Vector2 panelSize = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(Screen.width, screenHeight));
            var panelRect = new Rect(0f, 0f, panelSize.x, panelSize.y);

            // The HUD's own furniture goes in first, so no name is drawn under it.
            placedLabels.Clear();
            Reserve(titleBlock.worldBound);
            Reserve(statusBar.worldBound);
            if (shownCountry >= 0) Reserve(infoPanel.worldBound);
            Reserve(capitalMarkerRect);

            foreach (int i in labelOrder)
            {
                ref CountryLabel entry = ref labels[i];

                float size = Mathf.Min(entry.fitSize * pixelsPerUnit, maxLabelSize);
                if (size < minLabelSize) size = pixelsPerUnit >= smallCountryZoom ? minLabelSize : 0f;

                var rect = default(Rect);
                Vector2 position = default;
                if (size > 0f)
                {
                    size = Mathf.Round(size * 2f) * 0.5f; // half-pixel steps, so zooming doesn't restyle every frame
                    Vector2 onScreen = cameraController.MapToScreen(entry.mapPoint);
                    position = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(onScreen.x, screenHeight - onScreen.y));

                    float width = entry.widthEm * size + 8f;
                    float height = size * 1.3f;
                    rect = new Rect(position.x - width * 0.5f, position.y - height * 0.5f, width, height);

                    // A name whose middle is off the screen would show as a stray letter or two.
                    if (!panelRect.Contains(position) || OverlapsPlaced(rect)) size = 0f;
                }

                if (size > 0f)
                {
                    placedLabels.Add(rect);
                    entry.anchor.style.translate = new Translate(position.x, position.y);
                    if (entry.size != size) entry.label.style.fontSize = size;
                    if (entry.size == 0f) entry.label.visible = true;
                }
                else if (entry.size != 0f)
                {
                    entry.label.visible = false;
                }

                entry.size = size;
            }
        }

        void Reserve(Rect rect)
        {
            if (rect.width > 0f && rect.height > 0f) placedLabels.Add(rect);
        }

        bool OverlapsPlaced(Rect rect)
        {
            foreach (Rect placed in placedLabels)
            {
                if (placed.Overlaps(rect)) return true;
            }

            return false;
        }

        /// <summary>Rough width of a name in a bold sans-serif face, as a multiple of the font size.</summary>
        static float EstimateWidthEm(string text)
        {
            float width = 0f;
            foreach (char c in text)
            {
                if (c == ' ') width += 0.3f;
                else if (c == '.' || c == ',' || c == '\'' || c == 'i' || c == 'l' || c == 'I') width += 0.3f;
                else if (c == 'm' || c == 'w' || c == 'M' || c == 'W') width += 0.9f;
                else if (char.IsUpper(c)) width += 0.72f;
                else width += 0.58f;
            }

            // Plus the letter spacing set in the stylesheet (1px per character, about 0.07 em at typical sizes).
            return Mathf.Max(1f, width + text.Length * 0.07f);
        }

        // ---- Capital marker, tooltip, coordinates ---------------------------------------------------

        void PlaceCapitalMarker()
        {
            CountryDefinition country = map.SelectedDefinition;
            bool show = country != null && country.hasCapitalLocation && !string.IsNullOrEmpty(country.capital);
            capitalMarker.EnableInClassList(HiddenClass, !show);
            capitalMarkerRect = default;
            if (!show) return;

            capitalMarkerLabel.text = country.capital;

            Vector2 onScreen = cameraController.MapToScreen(MapProjection.Project(country.capitalLonLat));
            Vector2 position = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(onScreen.x, Screen.height - onScreen.y));

            // Until the marker has been laid out with this name, its size is a guess.
            float width = capitalMarker.resolvedStyle.width;
            float height = capitalMarker.resolvedStyle.height;
            if (float.IsNaN(width) || width <= 0f) width = 32f + EstimateWidthEm(country.capital) * 13f;
            if (float.IsNaN(height) || height <= 0f) height = 20f;

            capitalMarker.style.translate = new Translate(position.x, position.y - height * 0.5f);

            // The dot is centred on the capital and the name runs to its right.
            capitalMarkerRect = new Rect(position.x - 8f, position.y - height * 0.5f - 2f, width + 4f, height + 4f);
        }

        void UpdatePointerReadouts()
        {
            bool onMap = input != null && !input.PointerOverHud;
            Vector2 pointer = input != null ? input.PointerPosition : default;
            onMap &= pointer.x >= 0f && pointer.y >= 0f && pointer.x <= Screen.width && pointer.y <= Screen.height;

            coordinates.EnableInClassList(HiddenClass, !onMap);
            if (onMap)
            {
                Vector2 lonLat = MapProjection.Unproject(cameraController.ScreenToMap(pointer));
                coordinates.text = CountryFormat.Coordinates(lonLat.x, lonLat.y);
            }

            // The selected country is already named in the panel, so it gets no tooltip.
            int hovered = onMap ? map.HoveredCountry : -1;
            if (hovered == map.SelectedCountry) hovered = -1;
            tooltip.EnableInClassList(HiddenClass, hovered < 0);
            if (hovered < 0) return;

            string hoveredName = map.Data[hovered].longName;
            if (tooltip.text != hoveredName) tooltip.text = hoveredName;

            IPanel panel = root.panel;
            Vector2 position = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pointer.x, Screen.height - pointer.y));
            Vector2 panelSize = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(Screen.width, Screen.height));

            float width = tooltip.resolvedStyle.width;
            float height = tooltip.resolvedStyle.height;
            if (float.IsNaN(width)) width = 120f;
            if (float.IsNaN(height)) height = 28f;

            // Below and to the right of the pointer, flipping to the other side at the screen's edges.
            float x = position.x + 18f;
            float y = position.y + 22f;
            if (x + width > panelSize.x - 8f) x = position.x - width - 12f;
            if (y + height > panelSize.y - 8f) y = position.y - height - 12f;
            tooltip.style.translate = new Translate(x, y);
        }
    }
}
