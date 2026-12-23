using System;
using System.Collections.Generic;
using GrandStrat.Map;
using UnityEngine;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    /// <summary>
    /// The map screen's HUD: the menu and the windows it opens, the panel describing the selected
    /// country or province, the tooltip for whatever the pointer is over, the names and unit counts
    /// drawn over the map, and the marker on the selection's main city.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(100)] // after the camera has moved, so labels don't trail a frame behind it
    [DisallowMultipleComponent]
    public sealed partial class MapHud : MonoBehaviour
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

        [Header("Province names")]
        [Tooltip("A province gets its name once the name fits inside it at this size.")]
        [SerializeField, Min(4f)] float minProvinceLabelSize = 10f;
        [SerializeField, Min(4f)] float maxProvinceLabelSize = 14f;
        [SerializeField, Min(0)] int maxProvinceLabels = 70;

        [Header("City names")]
        [SerializeField, Min(0)] int maxCityLabels = 90;

        [Header("Panel")]
        [SerializeField, Min(1)] int countryCityRows = 6;
        [SerializeField, Min(1)] int provinceCityRows = 8;
        [Tooltip("How close the camera goes when a city is picked from a list, as the height of the view in map units.")]
        [SerializeField, Min(1f)] float cityViewHeight = 14f;

        UIDocument document;
        VisualElement root;

        VisualElement labelLayer, cityMarker, statusBar, infoPanel, swatch, tooltip;
        VisualElement countryBody, provinceBody;
        Label cityMarkerLabel, coordinates, hint, tooltipTitle, tooltipDetail;
        Label panelName, panelSubtitle, panelStatus;

        Label populationValue, populationNote, gdpValue, gdpNote, gdpPerPersonValue, areaValue, areaNote;
        Label capitalValue, regionValue, densityValue, codeValue;
        Label countryCitiesNone, neighborsTitle, neighborsNone;
        VisualElement countryCityList, neighborList;

        Label provinceAreaValue, provinceAreaNote, provinceCityValue, provinceCityNote;
        Label provinceBordersValue, provinceCodeValue;
        Label provinceCitiesTitle, provinceCitiesNone, provinceNeighborsTitle, provinceNeighborsNone;
        VisualElement provinceOriginRow, provinceCityList, provinceNeighborList;
        Button provinceOwnerButton, provinceOriginButton;

        struct CountryLabel
        {
            public VisualElement anchor;
            public Label label;
            public Vector2 mapPoint;   // where the name goes, in map space
            public float fitSize;      // the largest font size that keeps the name on land, in map units; 0 for a country with no land
            public float widthEm;      // estimated text width at a font size of 1
            public float size;         // current font size, or 0 when hidden
            public double area;        // land held, which decides who gets label space first
        }

        struct ProvinceLabel
        {
            public Vector2 mapPoint;
            public float fitSize;
            public float widthEm;
            public bool measured;
            public bool skip;          // the province is a whole country, whose own name already covers it
        }

        delegate bool RowSpan(float y, float preferX, out float left, out float right);

        CountryLabel[] labels = Array.Empty<CountryLabel>();
        int[] labelOrder = Array.Empty<int>();      // most land first, so big countries win label space
        ProvinceLabel[] provinceLabels = Array.Empty<ProvinceLabel>();
        int[] provinceOrder = Array.Empty<int>();   // largest first
        LabelPool cityPool, provincePool;
        MapGeometry labelsGeometry;

        readonly List<Rect> placedLabels = new List<Rect>();
        readonly List<float> crossings = new List<float>(64);
        readonly List<int> indexScratch = new List<int>();
        readonly HashSet<int> countriesToRefit = new HashSet<int>();
        Rect cityMarkerRect;    // where the city marker is, in panel space; empty when it's hidden
        int markerCity = -1;    // the city the marker stands on, which then needs no name of its own

        Vector3 lastView;       // camera x, y, size
        Vector2 lastScreen;
        bool layoutDirty = true;
        bool panelDirty = true;
        int shownCountry = -1;
        int shownProvince = -1;
        int labelledSelection = -1;
        int hintState = -1;

        public void Configure(WorldMapView mapView, MapCameraController controller, MapInputController inputController)
        {
            map = mapView;
            cameraController = controller;
            input = inputController;
        }

        void OnEnable()
        {
            document = GetComponent<UIDocument>();
            UseScaledPanel();
            if (map != null)
            {
                map.SelectionChanged += OnSelectionChanged;
                map.OwnerChanged += OnOwnerChanged;
            }

            if (session != null)
            {
                session.Changed += OnSessionChanged;
                session.ResearchCompleted += OnResearchCompleted;
                session.BuildingCompleted += OnBuildingCompleted;
                session.UnitReady += OnUnitReady;
                session.UpkeepShort += OnUpkeepShort;
            }

            ListenToWar();
            ListenToTrade();
        }

        void OnDisable()
        {
            if (map != null)
            {
                map.SelectionChanged -= OnSelectionChanged;
                map.OwnerChanged -= OnOwnerChanged;
            }

            if (session != null)
            {
                session.Changed -= OnSessionChanged;
                session.ResearchCompleted -= OnResearchCompleted;
                session.BuildingCompleted -= OnBuildingCompleted;
                session.UnitReady -= OnUnitReady;
                session.UpkeepShort -= OnUpkeepShort;
            }

            StopListeningToWar();
            StopListeningToTrade();
            if (input != null) input.EscapeTaken = false;
            ReleaseScaledPanel();
            root = null;
        }

        void OnSelectionChanged()
        {
            panelDirty = true;

            // Whatever was being chosen from a list of provinces, the map has now been asked instead.
            buildPicking = militaryPicking = false;
        }

        void OnOwnerChanged(int province, int previous, int current)
        {
            // Both countries have a new shape, so their names may need to move, and the panel may be showing either.
            countriesToRefit.Add(previous);
            countriesToRefit.Add(current);
            panelDirty = true;
        }

        void LateUpdate()
        {
            ApplyDisplayScale();
            if (!EnsureBound() || map == null || cameraController == null) return;

            ApplyCanvasWidth();
            ApplyClearView();
            if (!map.IsBuilt)
            {
                ClearLabels();
                return;
            }

            if (labelsGeometry != map.Geometry) BuildLabels();
            if (countriesToRefit.Count > 0) RefitCountryLabels();

            // A game starts with nobody in charge of anything, so the first thing shown is who there is to be.
            if (!welcomed && Economy != null)
            {
                welcomed = true;
                if (!session.HasPlayer) SetWindow(HudWindow.Countries);
            }

            HandleWindowKeys();
            if (panelDirty || shownCountry != map.SelectedCountry || shownProvince != map.SelectedProvince) ShowSelection();
            if (economyDirty) ShowEconomy();
            Fly();

            bool provinces = map.Style.ShowsProvinces(cameraController.ViewHeight);
            int hints = provinces ? 1 : 0;
            if (hintState != hints)
            {
                hintState = hints;
                hint.text = provinces
                    ? "Drag to move, scroll to zoom. Click a province, or zoom out to pick whole countries."
                    : "Drag to move, scroll to zoom. Click a country, or zoom in to pick its provinces.";
            }

            Vector2 cameraPosition = cameraController.transform.position;
            var view = new Vector3(cameraPosition.x, cameraPosition.y, cameraController.Camera.orthographicSize);
            var screen = new Vector2(Screen.width, Screen.height);
            if (layoutDirty || view != lastView || screen != lastScreen)
            {
                lastView = view;
                lastScreen = screen;
                layoutDirty = false;
                PlaceCityMarker();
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
            cityMarker = root.Q("cityMarker");
            cityMarkerLabel = root.Q<Label>("cityMarkerLabel");
            statusBar = root.Q("statusBar");
            coordinates = root.Q<Label>("coordinates");
            hint = root.Q<Label>("hint");
            tooltip = root.Q("tooltip");
            tooltipTitle = root.Q<Label>("tooltipTitle");
            tooltipDetail = root.Q<Label>("tooltipDetail");

            infoPanel = root.Q("infoPanel");
            swatch = root.Q("swatch");
            panelName = root.Q<Label>("panelName");
            panelSubtitle = root.Q<Label>("panelSubtitle");
            panelStatus = root.Q<Label>("panelStatus");
            countryBody = root.Q("countryBody");
            provinceBody = root.Q("provinceBody");

            populationValue = root.Q<Label>("populationValue");
            populationNote = root.Q<Label>("populationNote");
            gdpValue = root.Q<Label>("gdpValue");
            gdpNote = root.Q<Label>("gdpNote");
            gdpPerPersonValue = root.Q<Label>("gdpPerPersonValue");
            areaValue = root.Q<Label>("areaValue");
            areaNote = root.Q<Label>("areaNote");
            capitalValue = root.Q<Label>("capitalValue");
            regionValue = root.Q<Label>("regionValue");
            densityValue = root.Q<Label>("densityValue");
            codeValue = root.Q<Label>("codeValue");
            countryCityList = root.Q("countryCityList");
            countryCitiesNone = root.Q<Label>("countryCitiesNone");
            neighborsTitle = root.Q<Label>("neighborsTitle");
            neighborList = root.Q("neighborList");
            neighborsNone = root.Q<Label>("neighborsNone");

            provinceAreaValue = root.Q<Label>("provinceAreaValue");
            provinceAreaNote = root.Q<Label>("provinceAreaNote");
            provinceCityValue = root.Q<Label>("provinceCityValue");
            provinceCityNote = root.Q<Label>("provinceCityNote");
            provinceBordersValue = root.Q<Label>("provinceBordersValue");
            provinceOwnerButton = root.Q<Button>("provinceOwnerButton");
            provinceOriginRow = root.Q("provinceOriginRow");
            provinceOriginButton = root.Q<Button>("provinceOriginButton");
            provinceCodeValue = root.Q<Label>("provinceCodeValue");
            provinceCitiesTitle = root.Q<Label>("provinceCitiesTitle");
            provinceCityList = root.Q("provinceCityList");
            provinceCitiesNone = root.Q<Label>("provinceCitiesNone");
            provinceNeighborsTitle = root.Q<Label>("provinceNeighborsTitle");
            provinceNeighborList = root.Q("provinceNeighborList");
            provinceNeighborsNone = root.Q<Label>("provinceNeighborsNone");

            Button locate = root.Q<Button>("locateButton");
            locate.focusable = false;
            locate.clicked += FlyToSelection;

            Button close = root.Q<Button>("closeButton");
            close.focusable = false;
            close.clicked += () => map.ClearSelection();

            provinceOwnerButton.focusable = false;
            provinceOwnerButton.clicked += () =>
            {
                if (map.IsBuilt && map.SelectedProvince >= 0) SelectAndShowCountry(map.Territory.OwnerOf(map.SelectedProvince));
            };

            provinceOriginButton.focusable = false;
            provinceOriginButton.clicked += () =>
            {
                if (map.IsBuilt && map.SelectedProvince >= 0) SelectAndShowCountry(map.Territory.StartOwnerOf(map.SelectedProvince));
            };

            BindEconomy();
            BindInfrastructure();
            BindForces();
            BindWar();
            BindTrade();
            BindMenu();

            cityMarker.usageHints = UsageHints.DynamicTransform;
            tooltip.usageHints = UsageHints.DynamicTransform;

            // Names on the map keep clear of these, so they have to be laid out again when one changes size.
            foreach (VisualElement furniture in new[]
                     {
                         topBar, menuRail, noticeList, statusBar, zoomBar, infoPanel, cityMarker,
                         countriesWindow, researchWindow, buildWindow, tradeWindow, militaryWindow, warWindow, helpWindow, drawBar, tradeBar,
                     })
            {
                furniture.RegisterCallback<GeometryChangedEvent>(_ => layoutDirty = true);
            }

            // The elements are new, so everything shown in them has to be filled in again.
            labelsGeometry = null;
            cityPool = provincePool = unitPool = frontPool = null;
            shownCountry = shownProvince = -1;
            labelledSelection = -1;
            hintState = -1;
            layoutDirty = panelDirty = economyDirty = true;
            return true;
        }

        // ---- Panel ----------------------------------------------------------------------------------

        void ShowSelection()
        {
            shownCountry = map.SelectedCountry;
            shownProvince = map.SelectedProvince;
            panelDirty = false;
            layoutDirty = true;
            economyDirty = true;    // the figures that change as the game runs are filled in by ShowEconomy

            // A country's name is picked out on the map while the whole country is selected.
            if (labelledSelection >= 0 && labelledSelection < labels.Length)
            {
                labels[labelledSelection].label.RemoveFromClassList(SelectedLabelClass);
            }

            labelledSelection = shownProvince < 0 && shownCountry >= 0 && shownCountry < labels.Length ? shownCountry : -1;
            if (labelledSelection >= 0) labels[labelledSelection].label.AddToClassList(SelectedLabelClass);

            ShowInfoPanel();
            if (!HasSelection) return;

            bool province = shownProvince >= 0 && shownProvince < map.Data.provinces.Count;
            countryBody.EnableInClassList(HiddenClass, province);
            provinceBody.EnableInClassList(HiddenClass, !province);
            if (province) ShowProvince(shownProvince);
            else ShowCountry(shownCountry);
        }

        void ShowCountry(int index)
        {
            WorldMapData data = map.Data;
            Territory territory = map.Territory;
            CountryDefinition country = data[index];

            swatch.style.backgroundColor = map.Style.CountryColor(country);
            panelName.text = string.IsNullOrEmpty(country.longName) ? country.name : country.longName;

            bool hasFormalName = !string.IsNullOrEmpty(country.formalName) && country.formalName != panelName.text;
            panelSubtitle.text = hasFormalName ? country.formalName : string.Empty;
            panelSubtitle.EnableInClassList(HiddenClass, !hasFormalName);

            // Land is what changes hands, so the area and what follows are for the provinces held right now.
            int held = territory.ProvincesOf(index).Count;
            areaValue.text = CountryFormat.Area(territory.AreaOf(index));
            areaNote.text = held == 0 ? "No territory" : held == 1 ? "1 province" : $"{CountryFormat.Number(held)} provinces";

            capitalValue.text = OrMissing(country.capital);
            regionValue.text = Region(country);
            codeValue.text = Codes(country);

            // Cities are listed most prominent first, so the first few a country holds are its biggest.
            countryCityList.Clear();
            int rows = 0;
            for (int i = 0; i < data.cities.Count && rows < countryCityRows; i++)
            {
                CityDefinition city = data.cities[i];
                if (territory.OwnerOf(city.province) != index) continue;

                string where = city.capitalOf == index ? "Capital" : data.provinces[city.province].name;
                countryCityList.Add(CityRow(i, where, true));
                rows++;
            }

            countryCitiesNone.EnableInClassList(HiddenClass, rows > 0);

            neighborList.Clear();
            territory.GetNeighbors(index, indexScratch);
            indexScratch.Sort((a, b) => string.CompareOrdinal(data[a].name, data[b].name));
            foreach (int neighbor in indexScratch)
            {
                int target = neighbor;
                neighborList.Add(Chip(data[target].name, () => SelectAndShowCountry(target)));
            }

            neighborsTitle.text = indexScratch.Count > 0 ? $"Borders ({indexScratch.Count})" : "Borders";
            neighborsNone.EnableInClassList(HiddenClass, indexScratch.Count > 0);
        }

        void ShowProvince(int index)
        {
            WorldMapData data = map.Data;
            Territory territory = map.Territory;
            ProvinceDefinition province = data.provinces[index];
            int owner = territory.OwnerOf(index);
            int origin = territory.StartOwnerOf(index);
            bool occupied = owner != origin;

            swatch.style.backgroundColor = map.Style.CountryColor(data[owner]);
            panelName.text = province.name;
            panelSubtitle.text = $"{CountryFormat.ProvinceType(province)} of {data[origin].name}";
            panelSubtitle.RemoveFromClassList(HiddenClass);
            panelStatus.text = occupied ? $"OCCUPIED BY {data[owner].name.ToUpperInvariant()}" : "PROVINCE";

            provinceAreaValue.text = CountryFormat.Area(province.areaKm2);
            double ownerArea = territory.AreaOf(owner);
            provinceAreaNote.text = ownerArea > 0 && province.areaKm2 > 0
                ? $"{Share(province.areaKm2 / ownerArea)} of {data[owner].name}"
                : string.Empty;

            int mainCity = province.MainCity;
            provinceCityValue.text = mainCity >= 0 ? data.cities[mainCity].name : CountryFormat.Missing;
            provinceCityNote.text = mainCity >= 0 && data.cities[mainCity].population > 0
                ? CountryFormat.CityPopulation(data.cities[mainCity].population) + " people"
                : string.Empty;

            int foreign = 0;
            foreach (int neighbor in province.neighbors)
            {
                if (territory.OwnerOf(neighbor) != owner) foreign++;
            }

            int borders = province.neighbors.Length;
            string coast = province.coastal ? "coastal" : "landlocked";
            provinceBordersValue.text = borders == 0
                ? (province.coastal ? "An island" : "None")
                : (borders == 1 ? "1 province" : $"{borders} provinces") + (foreign > 0 ? $"  ·  {foreign} foreign" : string.Empty) + "  ·  " + coast;

            provinceOwnerButton.text = data[owner].name;
            provinceOriginRow.EnableInClassList(HiddenClass, !occupied);
            provinceOriginButton.text = data[origin].name;
            provinceCodeValue.text = province.id;

            provinceCityList.Clear();
            int shown = Mathf.Min(province.cities.Length, provinceCityRows);
            for (int i = 0; i < shown; i++)
            {
                CityDefinition city = data.cities[province.cities[i]];
                string role = city.IsNationalCapital ? CountryFormat.CityRole(city, data) : city.adminCapital ? "Provincial capital" : string.Empty;
                provinceCityList.Add(CityRow(province.cities[i], role, false));
            }

            if (province.cities.Length > shown)
            {
                var more = new Label($"and {province.cities.Length - shown} more") { pickingMode = PickingMode.Ignore };
                more.AddToClassList("section__none");
                provinceCityList.Add(more);
            }

            provinceCitiesTitle.text = province.cities.Length > 0 ? $"Cities ({province.cities.Length})" : "Cities";
            provinceCitiesNone.EnableInClassList(HiddenClass, province.cities.Length > 0);

            provinceNeighborList.Clear();
            indexScratch.Clear();
            indexScratch.AddRange(province.neighbors);
            indexScratch.Sort((a, b) => string.CompareOrdinal(data.provinces[a].name, data.provinces[b].name));
            foreach (int neighbor in indexScratch)
            {
                int target = neighbor;
                Button chip = Chip(data.provinces[target].name, () => SelectAndShowProvince(target));
                if (territory.OwnerOf(target) != owner) chip.AddToClassList("chip--foreign");
                provinceNeighborList.Add(chip);
            }

            provinceNeighborsTitle.text = borders > 0 ? $"Neighbouring provinces ({borders})" : "Neighbouring provinces";
            provinceNeighborsNone.EnableInClassList(HiddenClass, borders > 0);
        }

        static Button Chip(string text, Action onClick)
        {
            var chip = new Button(onClick) { text = text, focusable = false };
            chip.AddToClassList("chip");
            return chip;
        }

        /// <summary>A line in a list of cities. Clicking it flies to the city.</summary>
        /// <param name="selectProvince">Whether clicking also selects the city's province.</param>
        Button CityRow(int cityIndex, string note, bool selectProvince)
        {
            CityDefinition city = map.Data.cities[cityIndex];

            var row = new Button(() => GoToCity(cityIndex, selectProvince)) { focusable = false };
            row.AddToClassList("city-row");

            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("city-row__dot");
            if (city.IsNationalCapital) dot.AddToClassList("city-row__dot--capital");
            row.Add(dot);

            row.Add(RowLabel(city.name, "city-row__name"));
            row.Add(RowLabel(note, "city-row__role"));
            row.Add(RowLabel(city.population > 0 ? CountryFormat.CityPopulation(city.population) : string.Empty, "city-row__population"));
            return row;
        }

        static Label RowLabel(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }

        void GoToCity(int city, bool selectProvince)
        {
            if (!map.IsBuilt || city < 0 || city >= map.CityPoints.Count) return;
            if (selectProvince) map.SelectProvince(map.Data.cities[city].province);
            FlyToPoint(map.CityPoints[city], cityViewHeight);
        }

        void SelectAndShowCountry(int country)
        {
            map.SelectCountry(country);
            FlyToSelection();
        }

        void SelectAndShowProvince(int province)
        {
            map.SelectProvince(province);
            FlyToSelection();
        }

        static string Share(double fraction)
        {
            if (fraction >= 0.995) return "All";
            if (fraction < 0.01) return "Under 1%";
            return Math.Round(fraction * 100).ToString("0") + "%";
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
            countriesToRefit.Clear();

            int count = data.Count;
            labels = new CountryLabel[count];
            labelOrder = new int[count];
            for (int i = 0; i < count; i++)
            {
                CountryDefinition country = data[i];

                var anchor = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                anchor.AddToClassList("map-label-anchor");
                var label = new Label(country.name) { pickingMode = PickingMode.Ignore, visible = false };
                label.AddToClassList("country-label");
                anchor.Add(label);
                labelLayer.Add(anchor);

                // Country names are letter-spaced by a pixel, about 0.07 em at typical sizes.
                labels[i] = new CountryLabel { anchor = anchor, label = label, widthEm = EstimateWidthEm(country.name, 1f, 0.07f) };
                labelOrder[i] = i;
                FitCountryLabel(i);
            }

            SortCountryLabels();

            // Province names are measured when they first come into view; most never do.
            int provinceCount = data.provinces.Count;
            provinceLabels = new ProvinceLabel[provinceCount];
            provinceOrder = new int[provinceCount];
            for (int p = 0; p < provinceCount; p++)
            {
                ProvinceDefinition province = data.provinces[p];
                provinceLabels[p] = new ProvinceLabel
                {
                    mapPoint = MapProjection.Project(province.labelLonLat),
                    widthEm = EstimateWidthEm(province.name, 0.92f, 0f),
                    skip = geometry.Provinces[p].polygonCount == 0 || province.name == data[province.country].name,
                };
                provinceOrder[p] = p;
            }

            Array.Sort(provinceOrder, (a, b) => data.provinces[b].areaKm2.CompareTo(data.provinces[a].areaKm2));

            cityPool = new LabelPool(labelLayer, "city-label", "city-label--left", "city-label--major");
            provincePool = new LabelPool(labelLayer, "province-label", "province-label--selected", null);
            unitPool = new LabelPool(labelLayer, "unit-badge", "unit-badge--mine", "unit-badge--idle", "unit-badge--fighting");

            countriesSummary.text =
                $"{count} countries, {CountryFormat.Number(provinceCount)} provinces and {CountryFormat.Number(data.cities.Count)} cities on the map";
            labelledSelection = -1;
            shownCountry = shownProvince = -1;
            layoutDirty = panelDirty = true;
        }

        /// <summary>Works out where a country's name goes and how big it can be, from the land the country holds now.</summary>
        void FitCountryLabel(int country)
        {
            Territory territory = map.Territory;
            ref CountryLabel entry = ref labels[country];
            entry.area = territory.AreaOf(country);
            entry.fitSize = 0f;
            if (!territory.TryGetFocusBounds(country, out Rect body)) return; // no land, no name

            // Natural Earth's hand-placed label point, as long as it is still on the country's land.
            Vector2 point = MapProjection.Project(map.Data[country].labelLonLat);
            int under = map.PickProvince(point);
            if (under < 0 || territory.OwnerOf(under) != country) point = body.center;

            RowSpan rowSpan = (float y, float preferX, out float left, out float right) =>
                territory.TryGetRowSpan(country, y, preferX, crossings, out left, out right);
            entry.fitSize = MeasureFit(rowSpan, body, entry.widthEm, ref point);
            entry.mapPoint = point;
        }

        void RefitCountryLabels()
        {
            foreach (int country in countriesToRefit)
            {
                if (country >= 0 && country < labels.Length) FitCountryLabel(country);
            }

            countriesToRefit.Clear();
            SortCountryLabels();
            layoutDirty = true;
        }

        void SortCountryLabels()
        {
            Array.Sort(labelOrder, (a, b) =>
            {
                int byArea = labels[b].area.CompareTo(labels[a].area);
                return byArea != 0 ? byArea : a.CompareTo(b);
            });
        }

        void MeasureProvinceLabel(int province)
        {
            MapGeometry geometry = map.Geometry;
            ref ProvinceLabel entry = ref provinceLabels[province];
            entry.measured = true;

            // The name goes on the piece of the province its label point is in, or the largest piece.
            ProvinceShape shape = geometry.Provinces[province];
            int polygon = -1;
            for (int p = shape.firstPolygon; p < shape.firstPolygon + shape.polygonCount; p++)
            {
                if (MapPicker.PolygonContains(geometry, p, entry.mapPoint))
                {
                    polygon = p;
                    break;
                }
            }

            Vector2 point = entry.mapPoint;
            if (polygon < 0)
            {
                polygon = shape.largestPolygon;
                point = geometry.Polygons[polygon].bounds.center;
            }

            int piece = polygon;
            RowSpan rowSpan = (float y, float preferX, out float left, out float right) =>
                MapPicker.TryGetRowSpan(geometry, piece, y, preferX, crossings, out left, out right);
            entry.fitSize = MeasureFit(rowSpan, geometry.Polygons[polygon].bounds, entry.widthEm, ref point);
            entry.mapPoint = point;
        }

        /// <summary>
        /// Finds the largest font size, in map units, at which a name centred near a point stays on
        /// land, and moves the point sideways to the middle of the land it found.
        ///
        /// The name has to fit across the rows at its top and bottom as well as its middle, so it stays
        /// inside a shape that narrows or is cut into by the sea.
        /// </summary>
        /// <param name="rowSpan">Finds the stretch of land along a horizontal line.</param>
        /// <param name="bounds">The extent of the land the name is going on.</param>
        static float MeasureFit(RowSpan rowSpan, Rect bounds, float widthEm, ref Vector2 point)
        {
            const float widthUse = 0.9f;   // how much of the available width a name may fill
            const float halfLine = 0.55f;  // half the height of a line of text, as a multiple of its font size

            float tallest = bounds.height * 0.5f;

            if (!rowSpan(point.y, point.x, out float left, out float right))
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
                    onLand = rowSpan(point.y + row * size * halfLine, middle, out float rowLeft, out float rowRight)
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
            provinceLabels = Array.Empty<ProvinceLabel>();
            provinceOrder = Array.Empty<int>();
            cityPool = provincePool = unitPool = frontPool = null;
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
            if (!topBar.ClassListContains(HiddenClass)) Reserve(topBar.worldBound);
            Reserve(menuRail.worldBound);
            if (noticeList.childCount > 0) Reserve(noticeList.worldBound);
            Reserve(statusBar.worldBound);
            Reserve(zoomBar.worldBound);
            if (!infoPanel.ClassListContains(HiddenClass)) Reserve(infoPanel.worldBound);

            VisualElement window = OpenWindowElement();
            if (window != null) Reserve(window.worldBound);
            VisualElement bar = MapBar();
            if (bar != null) Reserve(bar.worldBound);
            Reserve(cityMarkerRect);

            // Units first: where they are matters more than what the place is called.
            LayoutUnitBadges(panelRect, pixelsPerUnit);
            LayoutFrontLabels(panelRect);
            LayoutCountryLabels(panelRect, pixelsPerUnit);
            LayoutCityLabels(panelRect, panelScale);
            LayoutProvinceLabels(panelRect, pixelsPerUnit);
        }

        void LayoutCountryLabels(Rect panelRect, float pixelsPerUnit)
        {
            foreach (int i in labelOrder)
            {
                ref CountryLabel entry = ref labels[i];

                float size = Mathf.Min(entry.fitSize * pixelsPerUnit, maxLabelSize);
                if (entry.fitSize <= 0f) size = 0f;
                else if (size < minLabelSize) size = pixelsPerUnit >= smallCountryZoom ? minLabelSize : 0f;

                var rect = default(Rect);
                Vector2 position = default;
                if (size > 0f)
                {
                    size = Mathf.Round(size * 2f) * 0.5f; // half-pixel steps, so zooming doesn't restyle every frame
                    position = ToPanel(entry.mapPoint);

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

        /// <summary>
        /// Names the cities in view, the most prominent first, each beside its dot: to the right if
        /// there is room, otherwise to the left, otherwise not at all.
        /// </summary>
        void LayoutCityLabels(Rect panelRect, float panelScale)
        {
            cityPool.Begin();

            WorldMapData data = map.Data;
            MapStyle style = map.Style;
            IReadOnlyList<Vector2> points = map.CityPoints;
            float viewHeight = cameraController.ViewHeight;

            // The map draws its dots at the size the display calls for, as the HUD is drawn, but never under a pixel to the unit.
            float dotScale = panelScale * Mathf.Max(DisplayScale.For(Screen.width, Screen.height, DisplayScale.PixelRatio), 1f);

            for (int i = 0; i < points.Count; i++)
            {
                CityDefinition city = data.cities[i];
                if (!style.ShowsCityTier(city.tier, viewHeight)) continue;

                Vector2 position = ToPanel(points[i]);
                if (!panelRect.Contains(position)) continue;

                float radius = 0.5f * style.CitySize(city) * dotScale;
                var dot = new Rect(position.x - radius - 1f, position.y - radius - 1f, radius * 2f + 2f, radius * 2f + 2f);

                // The marker on the selection's main city already names it.
                if (i != markerCity && cityPool.Shown < maxCityLabels)
                {
                    bool major = city.tier <= 2 || city.IsNationalCapital;
                    float fontSize = major ? 13f : 12f;
                    float width = EstimateWidthEm(city.name, major ? 1f : 0.92f, 0f) * fontSize + 4f;
                    float height = fontSize * 1.25f;
                    float gap = radius + 3f;

                    var right = new Rect(position.x + gap, position.y - height * 0.5f, width, height);
                    var left = new Rect(position.x - gap - width, position.y - height * 0.5f, width, height);
                    if (right.xMax <= panelRect.xMax && !OverlapsPlaced(right))
                    {
                        placedLabels.Add(right);
                        cityPool.Show(i, city.name, new Vector2(position.x + gap, position.y), 0f, false, major);
                    }
                    else if (left.xMin >= panelRect.xMin && !OverlapsPlaced(left))
                    {
                        placedLabels.Add(left);
                        cityPool.Show(i, city.name, new Vector2(position.x - gap, position.y), 0f, true, major);
                    }
                }

                // Named or not, later names keep off the dot.
                placedLabels.Add(dot);
            }

            cityPool.End();
        }

        /// <summary>Names the provinces in view once the map is close enough to pick them, the largest first.</summary>
        void LayoutProvinceLabels(Rect panelRect, float pixelsPerUnit)
        {
            provincePool.Begin();

            if (maxProvinceLabels > 0 && map.Style.ShowsProvinces(cameraController.ViewHeight))
            {
                WorldMapData data = map.Data;
                float smallest = minProvinceLabelSize / pixelsPerUnit; // in map units

                foreach (int p in provinceOrder)
                {
                    if (provincePool.Shown >= maxProvinceLabels) break;

                    ref ProvinceLabel entry = ref provinceLabels[p];
                    if (entry.skip) continue;
                    if (entry.measured && entry.fitSize < smallest) continue;

                    Vector2 position = ToPanel(entry.mapPoint);
                    if (!panelRect.Contains(position)) continue;

                    if (!entry.measured)
                    {
                        MeasureProvinceLabel(p);
                        if (entry.fitSize < smallest) continue;
                        position = ToPanel(entry.mapPoint);
                    }

                    float size = Mathf.Min(entry.fitSize * pixelsPerUnit, maxProvinceLabelSize);
                    size = Mathf.Round(size * 2f) * 0.5f;
                    float width = entry.widthEm * size + 6f;
                    float height = size * 1.25f;
                    var rect = new Rect(position.x - width * 0.5f, position.y - height * 0.5f, width, height);
                    if (OverlapsPlaced(rect)) continue;

                    placedLabels.Add(rect);
                    provincePool.Show(p, data.provinces[p].name, position, size, p == shownProvince, false);
                }
            }

            provincePool.End();
        }

        /// <summary>Where a map-space point is in the panel, on the nearest repeat of the map.</summary>
        Vector2 ToPanel(Vector2 mapPoint)
        {
            Vector2 onScreen = cameraController.MapToScreen(mapPoint);
            return RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(onScreen.x, Screen.height - onScreen.y));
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

        /// <summary>Rough width of a name in a sans-serif face, as a multiple of the font size.</summary>
        /// <param name="face">1 for bold; a little less for a regular or italic face.</param>
        /// <param name="letterSpacingEm">Extra space after each character set in the stylesheet, in ems.</param>
        static float EstimateWidthEm(string text, float face, float letterSpacingEm)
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

            return Mathf.Max(1f, width * face + text.Length * letterSpacingEm);
        }

        /// <summary>
        /// A set of names that come and go as the map moves. Each name keeps its element for as long as
        /// it stays in view, so panning doesn't rewrite text; elements are reused once a name leaves.
        /// </summary>
        sealed class LabelPool
        {
            struct Slot
            {
                public VisualElement anchor;
                public Label label;
                public int key;      // what the element is showing, or -1 when free
                public int pass;     // the last layout pass that used it
                public float fontSize;
                public bool first, second, third;
                public string text;
            }

            readonly VisualElement layer;
            readonly string labelClass, firstClass, secondClass, thirdClass;
            readonly List<Slot> slots = new List<Slot>();
            readonly Dictionary<int, int> slotOfKey = new Dictionary<int, int>();
            readonly Stack<int> free = new Stack<int>();
            int pass;

            /// <param name="firstClass">Class added to a name shown with <c>first</c> set.</param>
            /// <param name="secondClass">Class added to a name shown with <c>second</c> set.</param>
            /// <param name="thirdClass">Class added to a name shown with <c>third</c> set.</param>
            public LabelPool(VisualElement layer, string labelClass, string firstClass, string secondClass, string thirdClass = null)
            {
                this.layer = layer;
                this.labelClass = labelClass;
                this.firstClass = firstClass;
                this.secondClass = secondClass;
                this.thirdClass = thirdClass;
            }

            /// <summary>How many names have been shown in this pass.</summary>
            public int Shown { get; private set; }

            public void Begin()
            {
                pass++;
                Shown = 0;
            }

            /// <param name="key">Identifies the thing being named, so it keeps its element between passes.</param>
            /// <param name="fontSize">Font size to set, or 0 to leave it to the stylesheet.</param>
            public void Show(int key, string text, Vector2 position, float fontSize, bool first, bool second, bool third = false)
            {
                if (!slotOfKey.TryGetValue(key, out int index))
                {
                    if (free.Count > 0)
                    {
                        index = free.Pop();
                    }
                    else
                    {
                        var anchor = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                        anchor.AddToClassList("map-label-anchor");
                        var label = new Label { pickingMode = PickingMode.Ignore, visible = false };
                        label.AddToClassList(labelClass);
                        anchor.Add(label);
                        layer.Add(anchor);
                        slots.Add(new Slot { anchor = anchor, label = label, key = -1 });
                        index = slots.Count - 1;
                    }

                    Slot claimed = slots[index];
                    claimed.key = key;
                    slots[index] = claimed;
                    slotOfKey[key] = index;
                }

                Slot slot = slots[index];
                slot.pass = pass;

                // A name never changes, but a count does.
                if (slot.text != text)
                {
                    slot.label.text = text;
                    slot.text = text;
                }

                slot.anchor.style.translate = new Translate(position.x, position.y);

                if (fontSize > 0f && slot.fontSize != fontSize)
                {
                    slot.label.style.fontSize = fontSize;
                    slot.fontSize = fontSize;
                }

                if (firstClass != null && slot.first != first)
                {
                    slot.label.EnableInClassList(firstClass, first);
                    slot.first = first;
                }

                if (secondClass != null && slot.second != second)
                {
                    slot.label.EnableInClassList(secondClass, second);
                    slot.second = second;
                }

                if (thirdClass != null && slot.third != third)
                {
                    slot.label.EnableInClassList(thirdClass, third);
                    slot.third = third;
                }

                slot.label.visible = true;
                slots[index] = slot;
                Shown++;
            }

            /// <summary>Hides and frees every name that wasn't shown in this pass.</summary>
            public void End()
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    Slot slot = slots[i];
                    if (slot.key < 0 || slot.pass == pass) continue;

                    slot.label.visible = false;
                    slotOfKey.Remove(slot.key);
                    slot.key = -1;
                    slots[i] = slot;
                    free.Push(i);
                }
            }
        }

        // ---- City marker, tooltip, coordinates ------------------------------------------------------

        /// <summary>
        /// Puts the marker on the selection's main city: a selected province's chief city, or a
        /// selected country's capital.
        /// </summary>
        void PlaceCityMarker()
        {
            WorldMapData data = map.Data;
            string cityName = null;
            Vector2 lonLat = default;
            markerCity = -1;

            if (shownProvince >= 0 && shownProvince < data.provinces.Count)
            {
                markerCity = data.provinces[shownProvince].MainCity;
            }
            else if (shownCountry >= 0 && shownCountry < data.Count)
            {
                CountryDefinition country = data[shownCountry];
                markerCity = country.capitalCity;
                if (markerCity < 0 && country.hasCapitalLocation && !string.IsNullOrEmpty(country.capital))
                {
                    cityName = country.capital;
                    lonLat = country.capitalLonLat;
                }
            }

            if (markerCity >= 0 && markerCity < data.cities.Count)
            {
                cityName = data.cities[markerCity].name;
                lonLat = data.cities[markerCity].lonLat;
            }
            else
            {
                markerCity = -1;
            }

            bool show = cityName != null;
            cityMarker.EnableInClassList(HiddenClass, !show);
            cityMarkerRect = default;
            if (!show) return;

            cityMarkerLabel.text = cityName;
            Vector2 position = ToPanel(MapProjection.Project(lonLat));

            // Until the marker has been laid out with this name, its size is a guess.
            float width = cityMarker.resolvedStyle.width;
            float height = cityMarker.resolvedStyle.height;
            if (float.IsNaN(width) || width <= 0f) width = 32f + EstimateWidthEm(cityName, 0.92f, 0f) * 13f;
            if (float.IsNaN(height) || height <= 0f) height = 20f;

            cityMarker.style.translate = new Translate(position.x, position.y - height * 0.5f);

            // The dot is centred on the city and the name runs to its right.
            cityMarkerRect = new Rect(position.x - 9f, position.y - height * 0.5f - 2f, width + 5f, height + 4f);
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

            string title = string.Empty;
            string detail = string.Empty;
            bool show = onMap && DescribeHover(out title, out detail);
            tooltip.EnableInClassList(HiddenClass, !show);
            if (!show) return;

            if (tooltipTitle.text != title) tooltipTitle.text = title;
            if (tooltipDetail.text != detail) tooltipDetail.text = detail;
            tooltipDetail.EnableInClassList(HiddenClass, string.IsNullOrEmpty(detail));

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

        /// <summary>What to say about whatever the pointer is over. Returns false when there is nothing worth saying.</summary>
        bool DescribeHover(out string title, out string detail)
        {
            title = detail = string.Empty;
            WorldMapData data = map.Data;
            Territory territory = map.Territory;

            int city = map.HoveredCity;
            if (city >= 0)
            {
                CityDefinition definition = data.cities[city];
                title = definition.name;

                // A capital says whose; any other city says where it is.
                string place = definition.IsNationalCapital
                    ? CountryFormat.CityRole(definition, data)
                    : $"{data.provinces[definition.province].name}, {data[territory.OwnerOf(definition.province)].name}";
                detail = definition.population > 0
                    ? $"{place}  ·  {CountryFormat.CityPopulation(definition.population)}"
                    : place;
                return true;
            }

            // What is selected is already described in the panel, so it gets no tooltip.
            int province = map.HoveredProvince;
            if (province >= 0)
            {
                if (province == map.SelectedProvince) return false;

                ProvinceDefinition definition = data.provinces[province];
                int owner = territory.OwnerOf(province);
                title = definition.name;
                detail = territory.IsOccupied(province)
                    ? $"{CountryFormat.ProvinceType(definition)}  ·  occupied by {data[owner].name}"
                    : $"{CountryFormat.ProvinceType(definition)}  ·  {data[owner].name}";

                int stationed = Economy != null ? Economy.Forces.UnitsIn(province).Count : 0;
                if (stationed > 0) detail += Separator + CountWords(stationed);
                return true;
            }

            int country = map.HoveredCountry;
            if (country < 0 || (country == map.SelectedCountry && map.SelectedProvince < 0)) return false;

            title = data[country].longName;
            return true;
        }
    }
}
