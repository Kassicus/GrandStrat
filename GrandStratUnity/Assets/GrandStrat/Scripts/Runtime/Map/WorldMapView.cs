using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GrandStrat.Map
{
    /// <summary>
    /// Draws the world map and tracks which country is hovered and selected.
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

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int WidthId = Shader.PropertyToID("_WidthPx");
        static readonly int UnitsPerPixelId = Shader.PropertyToID("_MapUnitsPerPixel");
        static readonly int LineScaleId = Shader.PropertyToID("_MapLineScale");

        [SerializeField] WorldMapData data;
        [SerializeField] MapStyle style;

        [Header("Visible area")]
        [Tooltip("Northernmost latitude the camera can show.")]
        [SerializeField, Range(60f, 90f)] float northLimit = 85f;
        [Tooltip("Southernmost latitude the camera can show. Raising it hides more of Antarctica.")]
        [SerializeField, Range(-90f, -55f)] float southLimit = -78f;

        MapGeometry geometry;
        GameObject generatedRoot;
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

        Mesh hoverMesh, selectedMesh, outlineMesh;
        Material hoverMaterial, selectedMaterial, outlineMaterial;
        readonly List<GameObject> hoverObjects = new List<GameObject>();
        readonly List<GameObject> selectedObjects = new List<GameObject>();

        int hovered = -1;
        int selected = -1;

        /// <summary>Raised when the selected country changes. The argument is its index, or -1 for none.</summary>
        public event Action<int> SelectionChanged;

        /// <summary>Raised when the hovered country changes. The argument is its index, or -1 for none.</summary>
        public event Action<int> HoverChanged;

        public WorldMapData Data => data;
        public MapStyle Style => style;
        public MapGeometry Geometry => geometry;
        public bool IsBuilt => geometry != null;

        /// <summary>Index of the country under the pointer, or -1.</summary>
        public int HoveredCountry => hovered;

        /// <summary>Index of the selected country, or -1.</summary>
        public int SelectedCountry => selected;

        /// <summary>The selected country's facts, or null.</summary>
        public CountryDefinition SelectedDefinition => selected >= 0 && data != null ? data[selected] : null;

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

        /// <summary>Throws away the drawn map and builds it again from the current data and style.</summary>
        public void Rebuild()
        {
            int keepSelected = selected;
            Teardown();

            if (data == null || style == null || data.geometry == null) return;
            if (style.fillShader == null || style.lineShader == null)
            {
                Debug.LogWarning("The map style has no shaders assigned, so the map can't be drawn.", this);
                return;
            }

            geometry = data.LoadGeometry();
            if (geometry.CountryCount != data.Count)
            {
                Debug.LogError(
                    $"Map data lists {data.Count} countries but its geometry has {geometry.CountryCount}. Rebuild the map data.", this);
                geometry = null;
                return;
            }

            generatedRoot = new GameObject(GeneratedRootName) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
            generatedRoot.transform.SetParent(transform, false);

            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var colors = new Color[data.Count];
            for (int i = 0; i < colors.Length; i++)
            {
                // Vertex colours reach the shader untouched, so convert them to the space it works in.
                Color color = style.CountryColor(data[i]);
                colors[i] = linear ? color.linear : color;
            }

            Color ocean = linear ? style.ocean.linear : style.ocean;
            var oceanRect = Rect.MinMaxRect(MapProjection.MinX, ViewMinY - 60f, MapProjection.MaxX, ViewMaxY + 60f);

            Mesh oceanMesh = Own(MapMeshBuilder.BuildQuad(oceanRect, ocean));
            Mesh fillMesh = Own(MapMeshBuilder.BuildFill(geometry, colors));
            Mesh borderMesh = Own(MapMeshBuilder.BuildLines(geometry, kind => kind == EdgeKind.Border));
            Mesh coastMesh = Own(MapMeshBuilder.BuildLines(geometry, kind => kind == EdgeKind.Coast));
            hoverMesh = Own(new Mesh { name = "Hovered Country", hideFlags = HideFlags.DontSave });
            selectedMesh = Own(new Mesh { name = "Selected Country", hideFlags = HideFlags.DontSave });
            outlineMesh = Own(new Mesh { name = "Selection Outline", hideFlags = HideFlags.DontSave });

            Material fillMaterial = Own(NewMaterial(style.fillShader, "Map Fill", Color.white));
            Material borderMaterial = Own(NewLineMaterial("Map Borders", style.borderColor, style.borderWidth));
            Material coastMaterial = Own(NewLineMaterial("Map Coast", style.coastColor, style.coastWidth));
            hoverMaterial = Own(NewMaterial(style.fillShader, "Map Hover", style.hoverTint));
            selectedMaterial = Own(NewMaterial(style.fillShader, "Map Selected", style.selectedTint));
            outlineMaterial = Own(NewLineMaterial("Map Selection Outline", style.selectionOutlineColor, style.selectionOutlineWidth));

            for (int copy = -1; copy <= 1; copy++)
            {
                var copyRoot = new GameObject(copy == 0 ? "Centre" : copy < 0 ? "West repeat" : "East repeat")
                {
                    hideFlags = generatedRoot.hideFlags,
                };
                copyRoot.transform.SetParent(generatedRoot.transform, false);
                copyRoot.transform.localPosition = new Vector3(copy * MapProjection.MapWidth, 0f, 0f);

                AddLayer(copyRoot, "Ocean", oceanMesh, fillMaterial, 0);
                AddLayer(copyRoot, "Countries", fillMesh, fillMaterial, 1);
                hoverObjects.Add(AddLayer(copyRoot, "Hover", hoverMesh, hoverMaterial, 2));
                selectedObjects.Add(AddLayer(copyRoot, "Selected", selectedMesh, selectedMaterial, 3));
                AddLayer(copyRoot, "Borders", borderMesh, borderMaterial, 4);
                AddLayer(copyRoot, "Coast", coastMesh, coastMaterial, 5);
                selectedObjects.Add(AddLayer(copyRoot, "Selection Outline", outlineMesh, outlineMaterial, 6));
            }

            SetActive(hoverObjects, false);
            SetActive(selectedObjects, false);

            if (keepSelected >= 0 && keepSelected < data.Count) ApplySelection(keepSelected);
        }

        /// <summary>Index of the country at a map-space point, or -1 for open water.</summary>
        public int PickCountry(Vector2 mapPoint)
        {
            return geometry != null ? MapPicker.PickCountry(geometry, mapPoint) : -1;
        }

        public void SetHovered(int country)
        {
            if (geometry == null || country >= geometry.CountryCount) country = -1;
            if (country < 0) country = -1;
            if (country == hovered) return;

            hovered = country;
            RefreshHover();
            HoverChanged?.Invoke(hovered);
        }

        /// <summary>Selects a country by index. Pass -1 to clear the selection.</summary>
        public void Select(int country)
        {
            if (geometry == null || country >= geometry.CountryCount) country = -1;
            if (country < 0) country = -1;
            if (country == selected) return;

            ApplySelection(country);
            SelectionChanged?.Invoke(selected);
        }

        /// <summary>Selects a country by id, such as "FRA". Returns false when no country has that id.</summary>
        public bool Select(string countryId)
        {
            int index = data != null ? data.IndexOf(countryId) : -1;
            if (index < 0) return false;
            Select(index);
            return true;
        }

        public void ClearSelection()
        {
            Select(-1);
        }

        void ApplySelection(int country)
        {
            selected = country;
            if (selected >= 0)
            {
                MapMeshBuilder.BuildCountryFill(geometry, selected, selectedMesh);
                MapMeshBuilder.BuildLines(geometry, kind => kind != EdgeKind.Seam, selected, outlineMesh);
            }

            SetActive(selectedObjects, selected >= 0);
            RefreshHover();
        }

        void RefreshHover()
        {
            // The selected country is already highlighted, so hovering it adds nothing.
            bool show = hovered >= 0 && hovered != selected && geometry != null;
            if (show) MapMeshBuilder.BuildCountryFill(geometry, hovered, hoverMesh);
            SetActive(hoverObjects, show);
        }

        void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (geometry == null) return;

            // Lines are sized in pixels, so the line shader needs to know how big a pixel is for this camera.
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
            Shader.SetGlobalFloat(LineScaleId, pixelHeight / 1080f);
        }

        Material NewMaterial(Shader shader, string materialName, Color color)
        {
            var material = new Material(shader) { name = materialName, hideFlags = HideFlags.DontSave };
            material.SetColor(ColorId, color);
            return material;
        }

        Material NewLineMaterial(string materialName, Color color, float width)
        {
            Material material = NewMaterial(style.lineShader, materialName, color);
            material.SetFloat(WidthId, width);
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

            // Also sweeps up anything a previous session left behind.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name == GeneratedRootName) DestroyNow(child.gameObject);
            }

            foreach (UnityEngine.Object item in owned) DestroyNow(item);
            owned.Clear();

            generatedRoot = null;
            geometry = null;
            hoverMesh = selectedMesh = outlineMesh = null;
            hoverMaterial = selectedMaterial = outlineMaterial = null;
            hovered = -1;
            selected = -1;
        }

        static void DestroyNow(UnityEngine.Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }
    }
}
