using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GrandStrat.Map
{
    /// <summary>
    /// Draws the world map and tracks what is hovered and selected.
    ///
    /// The map is made of provinces. Each is filled in the colour of the country that holds it, and
    /// the border between two provinces is drawn as a country border or a province border depending
    /// on who holds each side. Both follow <see cref="Territory"/>, so giving a province to another
    /// country with <see cref="Territory.SetOwner"/> repaints the map.
    ///
    /// The map is built from <see cref="WorldMapData"/> when the component is enabled, in the editor as
    /// well as in play mode. Everything it creates is temporary and never saved into the scene.
    /// The map is drawn three times side by side so the camera can scroll around the world endlessly.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class WorldMapView : MonoBehaviour
    {
        const string GeneratedRootName = "Map (generated)";

        // The order the map's layers are drawn in. The gaps are for overlays: see AddFillOverlay and AddLineOverlay.
        public const int OceanOrder = 0, ProvinceOrder = 10, HoverOrder = 20, SelectedOrder = 30;
        public const int BorderOrder = 40, CoastOrder = 50, SelectionOutlineOrder = 60, CityOrder = 70;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int WidthId = Shader.PropertyToID("_WidthPx");
        static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        static readonly int SecondaryWidthId = Shader.PropertyToID("_SecondaryWidthPx");
        static readonly int CapitalColorId = Shader.PropertyToID("_CapitalColor");
        static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlinePx");
        static readonly int UnitsPerPixelId = Shader.PropertyToID("_MapUnitsPerPixel");
        static readonly int LineScaleId = Shader.PropertyToID("_MapLineScale");
        static readonly int ProvinceFadeId = Shader.PropertyToID("_MapProvinceFade");
        static readonly int CityTierFadeId = Shader.PropertyToID("_MapCityTierFade");

        [SerializeField] WorldMapData data;
        [SerializeField] MapStyle style;

        [Header("Visible area")]
        [Tooltip("Northernmost latitude the camera can show.")]
        [SerializeField, Range(60f, 90f)] float northLimit = 85f;
        [Tooltip("Southernmost latitude the camera can show. Raising it hides more of Antarctica.")]
        [SerializeField, Range(-90f, -55f)] float southLimit = -78f;

        MapGeometry geometry;
        Territory territory;
        GameObject generatedRoot;
        readonly List<GameObject> copyRoots = new List<GameObject>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

        Mesh fillMesh, borderMesh, hoverMesh, selectedMesh, outlineMesh;
        readonly List<GameObject> hoverObjects = new List<GameObject>();
        readonly List<GameObject> selectedObjects = new List<GameObject>();

        Color[] countryColors;      // each country's fill colour, in the colour space the shader works in
        Color[] fillColors;         // the fill mesh's vertex colours
        Color32[] borderStyles;     // the border mesh's vertex colours: which style each border is drawn in
        int[] borderVertexStart;    // where each arc's vertices start in the border mesh
        Vector2[] cityPoints = Array.Empty<Vector2>();

        bool[] setScratch = Array.Empty<bool>();
        readonly List<int> listScratch = new List<int>();
        readonly List<int> arcScratch = new List<int>();

        bool fillDirty, bordersDirty, hoverDirty, selectionDirty;

        int hoveredCountry = -1, hoveredProvince = -1, hoveredCity = -1;
        int selectedCountry = -1, selectedProvince = -1;

        /// <summary>Raised when the selected country or province changes, or the selected province changes hands.</summary>
        public event Action SelectionChanged;

        /// <summary>Raised when what the pointer is over changes.</summary>
        public event Action HoverChanged;

        /// <summary>Raised after a province changes hands: province, previous owner, new owner.</summary>
        public event Action<int, int, int> OwnerChanged;

        /// <summary>
        /// Raised after the map has been built again. Overlays added before are gone with the old
        /// map, so whoever wants them adds them again.
        /// </summary>
        public event Action Rebuilt;

        public WorldMapData Data => data;
        public MapStyle Style => style;
        public MapGeometry Geometry => geometry;
        public bool IsBuilt => geometry != null;

        /// <summary>
        /// Who holds each province. Created afresh, with every province in its starting owner's hands,
        /// each time the map is built.
        /// </summary>
        public Territory Territory => territory;

        /// <summary>Index of the country under the pointer, or -1.</summary>
        public int HoveredCountry => hoveredCountry;

        /// <summary>Index of the province under the pointer, or -1 when the pointer is picking whole countries.</summary>
        public int HoveredProvince => hoveredProvince;

        /// <summary>Index of the city under the pointer, or -1.</summary>
        public int HoveredCity => hoveredCity;

        /// <summary>Index of the selected country, or of the country holding the selected province. -1 for none.</summary>
        public int SelectedCountry => selectedCountry;

        /// <summary>Index of the selected province, or -1 when a whole country (or nothing) is selected.</summary>
        public int SelectedProvince => selectedProvince;

        /// <summary>The selected country's facts, or null.</summary>
        public CountryDefinition SelectedDefinition => selectedCountry >= 0 && data != null ? data[selectedCountry] : null;

        /// <summary>The selected province's facts, or null.</summary>
        public ProvinceDefinition SelectedProvinceDefinition =>
            selectedProvince >= 0 && data != null ? data.provinces[selectedProvince] : null;

        /// <summary>Where each city is in map space, in the same order as <see cref="WorldMapData.cities"/>.</summary>
        public IReadOnlyList<Vector2> CityPoints => cityPoints;

        /// <summary>Lowest map-space y the camera may show.</summary>
        public float ViewMinY => MapProjection.Project(0f, southLimit).y;

        /// <summary>Highest map-space y the camera may show.</summary>
        public float ViewMaxY => MapProjection.Project(0f, northLimit).y;

        public void Configure(WorldMapData mapData, MapStyle mapStyle)
        {
            data = mapData;
            style = mapStyle;
            if (isActiveAndEnabled) Rebuild();
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            Rebuild();
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            Teardown();
        }

        void LateUpdate()
        {
            Flush();
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            // Rebuilding creates objects, which Unity doesn't allow inside OnValidate itself.
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled) Rebuild();
            };
        }
#endif

        /// <summary>
        /// Throws away the drawn map and builds it again from the current data and style. Every
        /// province goes back to the country it starts with.
        /// </summary>
        public void Rebuild()
        {
            int keepCountry = selectedCountry;
            int keepProvince = selectedProvince;
            Teardown();

            if (data == null || style == null || data.geometry == null) return;
            if (style.fillShader == null || style.lineShader == null)
            {
                Debug.LogWarning("The map style has no shaders assigned, so the map can't be drawn.", this);
                return;
            }

            MapGeometry loaded = data.LoadGeometry();
            if (loaded.ProvinceCount != data.provinces.Count)
            {
                Debug.LogError(
                    $"Map data lists {data.provinces.Count} provinces but its geometry has {loaded.ProvinceCount}. Rebuild the map data.", this);
                return;
            }

            geometry = loaded;
            territory = data.CreateTerritory(geometry);
            territory.OwnerChanged += OnOwnerChanged;
            setScratch = new bool[geometry.ProvinceCount];

            generatedRoot = new GameObject(GeneratedRootName) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
            generatedRoot.transform.SetParent(transform, false);

            // Vertex colours reach the shader untouched, so convert them to the space it works in.
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            countryColors = new Color[data.Count];
            for (int i = 0; i < countryColors.Length; i++)
            {
                Color color = style.CountryColor(data[i]);
                countryColors[i] = linear ? color.linear : color;
            }

            fillColors = new Color[geometry.Points.Length];
            for (int p = 0; p < geometry.ProvinceCount; p++)
            {
                MapMeshBuilder.PaintProvince(geometry, p, countryColors[territory.OwnerOf(p)], fillColors);
            }

            Color ocean = linear ? style.ocean.linear : style.ocean;
            var oceanRect = Rect.MinMaxRect(MapProjection.MinX, ViewMinY - 60f, MapProjection.MaxX, ViewMaxY + 60f);

            Mesh oceanMesh = Own(MapMeshBuilder.BuildQuad(oceanRect, ocean));
            fillMesh = Own(MapMeshBuilder.BuildFill(geometry, fillColors));

            borderVertexStart = new int[geometry.Arcs.Length + 1];
            borderMesh = Own(MapMeshBuilder.BuildArcLines(geometry, a => geometry.Arcs[a].IsInterior, null, borderVertexStart));
            borderStyles = new Color32[borderMesh.vertexCount];
            for (int a = 0; a < geometry.Arcs.Length; a++) StyleBorder(a);
            borderMesh.SetColors(borderStyles);

            Mesh coastMesh = Own(MapMeshBuilder.BuildArcLines(geometry, a => geometry.Arcs[a].IsCoast));
            hoverMesh = Own(new Mesh { name = "Hover", hideFlags = HideFlags.DontSave });
            selectedMesh = Own(new Mesh { name = "Selection", hideFlags = HideFlags.DontSave });
            outlineMesh = Own(new Mesh { name = "Selection Outline", hideFlags = HideFlags.DontSave });

            Material fillMaterial = Own(NewMaterial(style.fillShader, "Map Fill", Color.white));
            Material borderMaterial = Own(NewLineMaterial(
                "Map Borders", style.borderColor, style.borderWidth, style.provinceBorderColor, style.provinceBorderWidth));
            Material coastMaterial = Own(NewLineMaterial("Map Coast", style.coastColor, style.coastWidth));
            Material hoverMaterial = Own(NewMaterial(style.fillShader, "Map Hover", style.hoverTint));
            Material selectedMaterial = Own(NewMaterial(style.fillShader, "Map Selected", style.selectedTint));
            Material outlineMaterial = Own(NewLineMaterial("Map Selection Outline", style.selectionOutlineColor, style.selectionOutlineWidth));

            Mesh cityMesh = null;
            Material cityMaterial = null;
            cityPoints = new Vector2[data.cities.Count];
            for (int i = 0; i < cityPoints.Length; i++) cityPoints[i] = MapProjection.Project(data.cities[i].lonLat);
            if (style.pointShader == null)
            {
                if (cityPoints.Length > 0) Debug.LogWarning("The map style has no point shader assigned, so cities aren't drawn.", this);
            }
            else if (cityPoints.Length > 0)
            {
                cityMesh = Own(MapMeshBuilder.BuildCityDots(data.cities, cityPoints, style));
                cityMaterial = Own(NewMaterial(style.pointShader, "Map Cities", style.cityColor));
                cityMaterial.SetColor(CapitalColorId, style.capitalColor);
                cityMaterial.SetColor(OutlineColorId, style.cityOutlineColor);
                cityMaterial.SetFloat(OutlineWidthId, style.cityOutlineWidth);
            }

            for (int copy = -1; copy <= 1; copy++)
            {
                var copyRoot = new GameObject(copy == 0 ? "Centre" : copy < 0 ? "West repeat" : "East repeat")
                {
                    hideFlags = generatedRoot.hideFlags,
                };
                copyRoot.transform.SetParent(generatedRoot.transform, false);
                copyRoot.transform.localPosition = new Vector3(copy * MapProjection.MapWidth, 0f, 0f);
                copyRoots.Add(copyRoot);

                AddLayer(copyRoot, "Ocean", oceanMesh, fillMaterial, OceanOrder);
                AddLayer(copyRoot, "Provinces", fillMesh, fillMaterial, ProvinceOrder);
                hoverObjects.Add(AddLayer(copyRoot, "Hover", hoverMesh, hoverMaterial, HoverOrder));
                selectedObjects.Add(AddLayer(copyRoot, "Selected", selectedMesh, selectedMaterial, SelectedOrder));
                AddLayer(copyRoot, "Borders", borderMesh, borderMaterial, BorderOrder);
                AddLayer(copyRoot, "Coast", coastMesh, coastMaterial, CoastOrder);
                selectedObjects.Add(AddLayer(copyRoot, "Selection Outline", outlineMesh, outlineMaterial, SelectionOutlineOrder));
                if (cityMesh != null) AddLayer(copyRoot, "Cities", cityMesh, cityMaterial, CityOrder);
            }

            SetActive(hoverObjects, false);
            SetActive(selectedObjects, false);

            if (keepProvince >= 0 && keepProvince < geometry.ProvinceCount)
            {
                selectedProvince = keepProvince;
                selectedCountry = territory.OwnerOf(keepProvince);
            }
            else if (keepCountry >= 0 && keepCountry < data.Count)
            {
                selectedCountry = keepCountry;
            }

            selectionDirty = hoverDirty = true;
            Flush();
            Rebuilt?.Invoke();
        }

        // ---- Overlays -------------------------------------------------------------------------------

        /// <summary>
        /// Adds a layer that tints provinces: fill its mesh with <see cref="FillOverlay"/>. It is
        /// drawn in every copy of the map and lasts until the map is rebuilt.
        /// </summary>
        /// <param name="order">Where it is drawn among the map's own layers: see the order constants.</param>
        /// <returns>The layer, or null while there is no map.</returns>
        public MapOverlay AddFillOverlay(string layerName, Color tint, int order)
        {
            if (geometry == null || style == null || style.fillShader == null) return null;

            Mesh mesh = Own(new Mesh { name = layerName, hideFlags = HideFlags.DontSave });
            return AddOverlay(layerName, mesh, Own(NewMaterial(style.fillShader, layerName, tint)), order);
        }

        /// <summary>
        /// Adds a layer of lines a fixed number of pixels wide: fill its mesh with
        /// <see cref="OutlineOverlay"/> or <see cref="BorderOverlay"/>.
        /// </summary>
        public MapOverlay AddLineOverlay(string layerName, Color color, float widthPixels, int order)
        {
            if (geometry == null || style == null || style.lineShader == null) return null;

            Mesh mesh = Own(new Mesh { name = layerName, hideFlags = HideFlags.DontSave });
            return AddOverlay(layerName, mesh, Own(NewLineMaterial(layerName, color, widthPixels)), order);
        }

        MapOverlay AddOverlay(string layerName, Mesh mesh, Material material, int order)
        {
            var objects = new List<GameObject>(copyRoots.Count);
            foreach (GameObject copyRoot in copyRoots)
            {
                GameObject layer = AddLayer(copyRoot, layerName, mesh, material, order);
                layer.SetActive(false);
                objects.Add(layer);
            }

            return new MapOverlay(mesh, material, objects);
        }

        /// <summary>Makes a fill overlay cover a set of provinces, and hides it when there are none.</summary>
        public void FillOverlay(MapOverlay overlay, IReadOnlyList<int> provinces)
        {
            if (overlay == null || geometry == null) return;

            bool any = provinces != null && provinces.Count > 0;
            if (any) MapMeshBuilder.BuildProvinceFill(geometry, provinces, overlay.Mesh);
            overlay.Visible = any;
        }

        /// <summary>Makes a line overlay run round the outside of a set of provinces, and hides it when there are none.</summary>
        public void OutlineOverlay(MapOverlay overlay, IReadOnlyList<int> provinces)
        {
            if (overlay == null || geometry == null) return;

            bool any = provinces != null && provinces.Count > 0;
            if (any)
            {
                foreach (int province in provinces) setScratch[province] = true;
                MapMeshBuilder.BuildOutline(geometry, provinces, setScratch, overlay.Mesh);
                foreach (int province in provinces) setScratch[province] = false;
            }

            overlay.Visible = any;
        }

        /// <summary>
        /// Makes a line overlay follow every border between two provinces that <paramref name="include"/>
        /// accepts, and hides it when there are none.
        /// </summary>
        public void BorderOverlay(MapOverlay overlay, Func<int, int, bool> include)
        {
            if (overlay == null || geometry == null) return;

            ArcInfo[] arcs = geometry.Arcs;
            MapMeshBuilder.BuildArcLines(
                geometry, a => arcs[a].IsInterior && !arcs[a].seam && include(arcs[a].left, arcs[a].right), overlay.Mesh);
            overlay.Visible = overlay.Mesh.vertexCount > 0;
        }

        /// <summary>
        /// Makes a line overlay follow runs of points in map space, each run a line of its own, and
        /// hides it when there are none. A run may go beyond the map's edge: the next copy shows the rest.
        /// </summary>
        public void LinesOverlay(MapOverlay overlay, IReadOnlyList<List<Vector2>> runs)
        {
            if (overlay == null || geometry == null) return;

            bool any = runs != null && runs.Count > 0;
            if (any) MapMeshBuilder.BuildPolylines(runs, overlay.Mesh);
            overlay.Visible = any && overlay.Mesh.vertexCount > 0;
        }

        /// <summary>Where a province's name goes, in map space: a point well inside it.</summary>
        public Vector2 ProvincePoint(int province)
        {
            return data != null && province >= 0 && province < data.provinces.Count
                ? MapProjection.Project(data.provinces[province].labelLonLat)
                : Vector2.zero;
        }

        // ---- Picking --------------------------------------------------------------------------------

        /// <summary>Index of the province at a map-space point, or -1 for open water.</summary>
        public int PickProvince(Vector2 mapPoint)
        {
            return geometry != null ? MapPicker.PickProvince(geometry, mapPoint) : -1;
        }

        /// <summary>Index of the country that holds the land at a map-space point, or -1 for open water.</summary>
        public int PickCountry(Vector2 mapPoint)
        {
            int province = PickProvince(mapPoint);
            return province >= 0 ? territory.OwnerOf(province) : -1;
        }

        /// <summary>
        /// Index of the city nearest a map-space point, or -1 when none is within reach. Only cities
        /// that can be seen at the given zoom count.
        /// </summary>
        /// <param name="reach">How close the point has to be, in map units.</param>
        /// <param name="viewHeight">Height of the camera's view in map units.</param>
        public int PickCity(Vector2 mapPoint, float reach, float viewHeight)
        {
            if (geometry == null || cityPoints.Length == 0) return -1;

            float x = MapProjection.WrapX(mapPoint.x);
            int best = -1;
            float bestSquared = reach * reach;
            for (int i = 0; i < cityPoints.Length; i++)
            {
                if (!style.ShowsCityTier(data.cities[i].tier, viewHeight)) continue;

                float dx = Mathf.Abs(cityPoints[i].x - x);
                if (dx > MapProjection.MapWidth * 0.5f) dx = MapProjection.MapWidth - dx;
                if (dx > reach) continue;

                float dy = cityPoints[i].y - mapPoint.y;
                float squared = dx * dx + dy * dy;

                // Cities are listed most prominent first, so a tie goes to the one that matters more.
                if (squared < bestSquared)
                {
                    bestSquared = squared;
                    best = i;
                }
            }

            return best;
        }

        // ---- Hover and selection --------------------------------------------------------------------

        /// <summary>
        /// Says what the pointer is over. Give a province to highlight just that province, or -1 to
        /// highlight the whole country. The city is only reported, for whoever shows a tooltip.
        /// </summary>
        public void SetHover(int country, int province = -1, int city = -1)
        {
            if (geometry == null)
            {
                country = province = city = -1;
            }
            else
            {
                if (province < 0 || province >= geometry.ProvinceCount) province = -1;
                if (province >= 0) country = territory.OwnerOf(province);
                if (country < 0 || country >= data.Count) country = -1;
                if (city < 0 || city >= cityPoints.Length) city = -1;
            }

            if (country == hoveredCountry && province == hoveredProvince && city == hoveredCity) return;

            bool highlightChanged = country != hoveredCountry || province != hoveredProvince;
            hoveredCountry = country;
            hoveredProvince = province;
            hoveredCity = city;
            if (highlightChanged) MarkDirty(ref hoverDirty);
            HoverChanged?.Invoke();
        }

        public void ClearHover()
        {
            SetHover(-1);
        }

        /// <summary>Selects a whole country by index. Pass -1 to clear the selection.</summary>
        public void SelectCountry(int country)
        {
            if (geometry == null || country < 0 || country >= data.Count) country = -1;
            ApplySelection(country, -1);
        }

        /// <summary>Selects a country by id, such as "FRA". Returns false when no country has that id.</summary>
        public bool SelectCountry(string countryId)
        {
            int index = data != null ? data.IndexOf(countryId) : -1;
            if (index < 0) return false;
            SelectCountry(index);
            return true;
        }

        /// <summary>Selects a single province by index. Pass -1 to clear the selection.</summary>
        public void SelectProvince(int province)
        {
            if (geometry == null || province < 0 || province >= geometry.ProvinceCount)
            {
                ApplySelection(-1, -1);
                return;
            }

            ApplySelection(territory.OwnerOf(province), province);
        }

        /// <summary>Selects a province by id, such as "FRA-2000". Returns false when no province has that id.</summary>
        public bool SelectProvince(string provinceId)
        {
            int index = data != null ? data.IndexOfProvince(provinceId) : -1;
            if (index < 0) return false;
            SelectProvince(index);
            return true;
        }

        public void ClearSelection()
        {
            ApplySelection(-1, -1);
        }

        void ApplySelection(int country, int province)
        {
            if (country == selectedCountry && province == selectedProvince) return;

            selectedCountry = country;
            selectedProvince = province;
            MarkDirty(ref selectionDirty);
            MarkDirty(ref hoverDirty);
            SelectionChanged?.Invoke();
        }

        // ---- Ownership ------------------------------------------------------------------------------

        void OnOwnerChanged(int province, int previous, int current)
        {
            MapMeshBuilder.PaintProvince(geometry, province, countryColors[current], fillColors);
            fillDirty = true;

            arcScratch.Clear();
            geometry.GetProvinceArcs(province, arcScratch);
            foreach (int arc in arcScratch) StyleBorder(arc);
            bordersDirty = true;

            bool selectionMoved = false;
            if (selectedProvince == province)
            {
                selectedCountry = current;
                selectionMoved = true;
            }
            else if (selectedProvince < 0 && (selectedCountry == previous || selectedCountry == current))
            {
                selectionDirty = true;
            }

            if (hoveredProvince == province) hoveredCountry = current;
            else if (hoveredProvince < 0 && (hoveredCountry == previous || hoveredCountry == current)) hoverDirty = true;

            if (!Application.isPlaying) Flush();

            OwnerChanged?.Invoke(province, previous, current);
            if (selectionMoved) SelectionChanged?.Invoke();
        }

        /// <summary>Sets which style an arc of the border mesh is drawn in, from who holds each side now.</summary>
        void StyleBorder(int arcIndex)
        {
            int start = borderVertexStart[arcIndex];
            int end = borderVertexStart[arcIndex + 1];
            if (start == end) return;

            Color32 lineStyle = territory.IsCountryBorder(geometry.Arcs[arcIndex]) ? MapMeshBuilder.MainLine : MapMeshBuilder.SecondaryLine;
            for (int v = start; v < end; v++) borderStyles[v] = lineStyle;
        }

        // ---- Drawing --------------------------------------------------------------------------------

        void MarkDirty(ref bool flag)
        {
            flag = true;

            // Outside play mode nothing ticks reliably, so changes are applied on the spot.
            if (!Application.isPlaying) Flush();
        }

        /// <summary>Pushes pending changes to the meshes. Called once a frame; several changes cost one update.</summary>
        void Flush()
        {
            if (geometry == null) return;

            if (fillDirty)
            {
                fillDirty = false;
                fillMesh.SetColors(fillColors);
            }

            if (bordersDirty)
            {
                bordersDirty = false;
                borderMesh.SetColors(borderStyles);
            }

            if (selectionDirty)
            {
                selectionDirty = false;
                bool show = selectedCountry >= 0 && CollectSet(selectedCountry, selectedProvince);
                if (show)
                {
                    MapMeshBuilder.BuildProvinceFill(geometry, listScratch, selectedMesh);
                    BuildOutline(outlineMesh);
                }

                SetActive(selectedObjects, show);
            }

            if (hoverDirty)
            {
                hoverDirty = false;

                // What is selected is already highlighted, so hovering it adds nothing.
                bool show = hoveredCountry >= 0 &&
                            !(hoveredCountry == selectedCountry && hoveredProvince == selectedProvince) &&
                            CollectSet(hoveredCountry, hoveredProvince);
                if (show) MapMeshBuilder.BuildProvinceFill(geometry, listScratch, hoverMesh);
                SetActive(hoverObjects, show);
            }
        }

        /// <summary>Fills the scratch list with one province, or with all of a country's. Returns false when there are none.</summary>
        bool CollectSet(int country, int province)
        {
            listScratch.Clear();
            if (province >= 0) listScratch.Add(province);
            else listScratch.AddRange(territory.ProvincesOf(country));
            return listScratch.Count > 0;
        }

        void BuildOutline(Mesh target)
        {
            foreach (int province in listScratch) setScratch[province] = true;
            MapMeshBuilder.BuildOutline(geometry, listScratch, setScratch, target);
            foreach (int province in listScratch) setScratch[province] = false;
        }

        void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (geometry == null) return;

            // Lines and dots are sized in pixels, so their shaders need to know how big a pixel is for this camera.
            float pixelHeight = Mathf.Max(1, camera.pixelHeight);
            float viewHeight;
            if (camera.orthographic)
            {
                viewHeight = camera.orthographicSize * 2f;
            }
            else
            {
                float distance = Mathf.Abs(Vector3.Dot(transform.position - camera.transform.position, camera.transform.forward));
                viewHeight = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            }

            Shader.SetGlobalFloat(UnitsPerPixelId, viewHeight / pixelHeight);
            // They are drawn at the size the display calls for, as the HUD is: thicker on a dense screen or a very large one.
            Shader.SetGlobalFloat(LineScaleId, DisplayScale.For(camera.pixelWidth, camera.pixelHeight, DisplayScale.PixelRatio));

            // Detail comes in as the view closes in.
            Shader.SetGlobalFloat(ProvinceFadeId, style.ProvinceVisibility(viewHeight));
            Shader.SetGlobalVector(CityTierFadeId, new Vector4(
                style.CityTierVisibility(1, viewHeight),
                style.CityTierVisibility(2, viewHeight),
                style.CityTierVisibility(3, viewHeight),
                style.CityTierVisibility(4, viewHeight)));
        }

        Material NewMaterial(Shader shader, string materialName, Color color)
        {
            var material = new Material(shader) { name = materialName, hideFlags = HideFlags.DontSave };
            material.SetColor(ColorId, color);
            return material;
        }

        Material NewLineMaterial(string materialName, Color color, float width)
        {
            return NewLineMaterial(materialName, color, width, color, width);
        }

        Material NewLineMaterial(string materialName, Color color, float width, Color secondaryColor, float secondaryWidth)
        {
            Material material = NewMaterial(style.lineShader, materialName, color);
            material.SetFloat(WidthId, width);
            material.SetColor(SecondaryColorId, secondaryColor);
            material.SetFloat(SecondaryWidthId, secondaryWidth);
            return material;
        }

        static GameObject AddLayer(GameObject parent, string layerName, Mesh mesh, Material material, int order)
        {
            var layer = new GameObject(layerName) { hideFlags = parent.hideFlags };
            layer.transform.SetParent(parent.transform, false);
            layer.AddComponent<MeshFilter>().sharedMesh = mesh;

            var meshRenderer = layer.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.sortingOrder = order;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return layer;
        }

        static void SetActive(List<GameObject> objects, bool active)
        {
            foreach (GameObject item in objects)
            {
                if (item != null && item.activeSelf != active) item.SetActive(active);
            }
        }

        T Own<T>(T item) where T : UnityEngine.Object
        {
            owned.Add(item);
            return item;
        }

        void Teardown()
        {
            hoverObjects.Clear();
            selectedObjects.Clear();
            copyRoots.Clear();

            // Also sweeps up anything a previous session left behind.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name == GeneratedRootName) DestroyNow(child.gameObject);
            }

            foreach (UnityEngine.Object item in owned) DestroyNow(item);
            owned.Clear();

            if (territory != null) territory.OwnerChanged -= OnOwnerChanged;

            generatedRoot = null;
            geometry = null;
            territory = null;
            fillMesh = borderMesh = hoverMesh = selectedMesh = outlineMesh = null;
            countryColors = null;
            fillColors = null;
            borderStyles = null;
            borderVertexStart = null;
            cityPoints = Array.Empty<Vector2>();
            fillDirty = bordersDirty = hoverDirty = selectionDirty = false;
            hoveredCountry = hoveredProvince = hoveredCity = -1;
            selectedCountry = selectedProvince = -1;
        }

        static void DestroyNow(UnityEngine.Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }
    }
}
