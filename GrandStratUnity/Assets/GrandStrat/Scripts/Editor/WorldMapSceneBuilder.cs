using System.Collections.Generic;
using System.IO;
using System.Linq;
using GrandStrat.Map;
using GrandStrat.Simulation;
using GrandStrat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace GrandStrat.EditorTools
{
    /// <summary>
    /// Creates the world map scene and the assets it needs. Everything it makes is an ordinary asset
    /// that can be edited afterwards; run it again only to start the scene over.
    /// </summary>
    public static class WorldMapSceneBuilder
    {
        public const string ScenePath = "Assets/GrandStrat/Scenes/WorldMap.unity";
        public const string StylePath = "Assets/GrandStrat/Settings/MapStyle.asset";
        public const string RulesPath = "Assets/GrandStrat/Settings/GameRules.asset";
        public const string PanelSettingsPath = "Assets/GrandStrat/UI/MapPanelSettings.asset";
        public const string ThemePath = "Assets/GrandStrat/UI/GrandStratTheme.tss";
        public const string HudPath = "Assets/GrandStrat/UI/MapHud/MapHud.uxml";

        const string FillShaderName = "GrandStrat/MapFill";
        const string LineShaderName = "GrandStrat/MapLine";
        const string PointShaderName = "GrandStrat/MapPoint";

        [MenuItem("GrandStrat/World Map/Create Map Scene", priority = 20)]
        static void CreateFromMenu()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Create Map Scene", $"{ScenePath} already exists. Replace it?", "Replace", "Cancel"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(Create());
        }

        /// <summary>Builds the scene, replacing any existing one, and opens it. Returns a summary.</summary>
        public static string Create()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene open = SceneManager.GetSceneAt(i);
                if (open.isDirty)
                {
                    throw new System.InvalidOperationException(
                        $"The open scene '{open.name}' has unsaved changes. Save or discard them before creating the map scene.");
                }
            }

            if (AssetDatabase.LoadAssetAtPath<WorldMapData>(NaturalEarthImporter.DataAssetPath) == null)
            {
                NaturalEarthImporter.Rebuild();
            }

            // Open the new scene before loading anything it will reference: replacing the open scene
            // unloads assets nothing is using, which would leave references taken earlier pointing at nothing.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var data = AssetDatabase.LoadAssetAtPath<WorldMapData>(NaturalEarthImporter.DataAssetPath);
            if (data == null) throw new FileNotFoundException("The baked map data is missing.", NaturalEarthImporter.DataAssetPath);
            MapStyle style = EnsureStyle();
            PanelSettings panelSettings = EnsurePanelSettings();
            var hudTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudPath);
            if (hudTree == null) throw new FileNotFoundException("The map HUD layout is missing.", HudPath);

            var mapObject = new GameObject("World Map");
            var map = mapObject.AddComponent<WorldMapView>();
            map.Configure(data, style);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 100f; // about the whole world; the controller fits it to the screen on play
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = style.ocean;
            cameraObject.transform.position = new Vector3(0f, (map.ViewMinY + map.ViewMaxY) * 0.5f, -10f);
            cameraObject.AddComponent<AudioListener>();
            camera.GetUniversalAdditionalCameraData();
            var cameraController = cameraObject.AddComponent<MapCameraController>();
            cameraController.Map = map;

            var hudObject = new GameObject("HUD");
            var document = hudObject.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = hudTree;
            var hud = hudObject.AddComponent<MapHud>();

            var input = mapObject.AddComponent<MapInputController>();
            input.Configure(map, cameraController, document);

            var sessionObject = new GameObject("Game");
            var session = sessionObject.AddComponent<GameSession>();
            session.Configure(map, EnsureRules());

            var frontView = mapObject.AddComponent<FrontMapView>();
            frontView.Configure(map, session);
            var tradeView = mapObject.AddComponent<TradeMapView>();
            tradeView.Configure(map, session);
            hud.Configure(map, cameraController, input, session, frontView, tradeView);

            foreach (Object changed in new Object[] { map, camera, cameraController, document, hud, input, session, frontView, tradeView })
            {
                EditorUtility.SetDirty(changed);
            }

            if (!map.IsBuilt || document.panelSettings == null || document.visualTreeAsset == null)
            {
                throw new System.InvalidOperationException("The map scene was put together but is missing its data, style or HUD.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException($"Could not save {ScenePath}.");

            // Make it the scene a build starts in.
            List<EditorBuildSettingsScene> buildScenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            buildScenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();

            AssetDatabase.SaveAssets();
            return $"Created {ScenePath} with {data.Count} countries, {data.provinces.Count} provinces and {data.cities.Count} cities, " +
                   "and made it the first scene in the build.";
        }

        /// <summary>
        /// Gives the open scene what draws wars and front lines on the map, if it has a map, a game
        /// and a HUD but was made before there were any. Nothing else in the scene is touched, and
        /// the scene is left for whoever asked to save.
        /// </summary>
        /// <returns>What was done, in a sentence.</returns>
        [MenuItem("GrandStrat/World Map/Add Front Lines To Open Scene", priority = 21)]
        public static string AddFrontView()
        {
            var map = Object.FindAnyObjectByType<WorldMapView>();
            var session = Object.FindAnyObjectByType<GameSession>();
            var hud = Object.FindAnyObjectByType<MapHud>();
            if (map == null || session == null || hud == null) return "The open scene has no map, game or HUD to add front lines to.";

            var frontView = map.GetComponent<FrontMapView>();
            bool added = frontView == null;
            if (added) frontView = Undo.AddComponent<FrontMapView>(map.gameObject);

            Undo.RecordObjects(new Object[] { frontView, hud }, "Add front lines");
            frontView.Configure(map, session);

            var serializedHud = new SerializedObject(hud);
            serializedHud.FindProperty("frontView").objectReferenceValue = frontView;
            serializedHud.ApplyModifiedProperties();

            EditorUtility.SetDirty(frontView);
            EditorUtility.SetDirty(hud);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);

            string message = added
                ? $"Added front lines to '{map.gameObject.scene.name}'. Save the scene to keep them."
                : $"'{map.gameObject.scene.name}' already draws front lines; its references were set again.";
            Debug.Log(message);
            return message;
        }

        /// <summary>
        /// Gives the open scene what draws resources and trade routes on the map, if it has a map, a
        /// game and a HUD but was made before there were any. Nothing else in the scene is touched,
        /// and the scene is left for whoever asked to save.
        /// </summary>
        /// <returns>What was done, in a sentence.</returns>
        [MenuItem("GrandStrat/World Map/Add Trade Routes To Open Scene", priority = 22)]
        public static string AddTradeView()
        {
            var map = Object.FindAnyObjectByType<WorldMapView>();
            var session = Object.FindAnyObjectByType<GameSession>();
            var hud = Object.FindAnyObjectByType<MapHud>();
            if (map == null || session == null || hud == null) return "The open scene has no map, game or HUD to add trade routes to.";

            var tradeView = map.GetComponent<TradeMapView>();
            bool added = tradeView == null;
            if (added) tradeView = Undo.AddComponent<TradeMapView>(map.gameObject);

            Undo.RecordObjects(new Object[] { tradeView, hud }, "Add trade routes");
            tradeView.Configure(map, session);

            var serializedHud = new SerializedObject(hud);
            serializedHud.FindProperty("tradeView").objectReferenceValue = tradeView;
            serializedHud.ApplyModifiedProperties();

            EditorUtility.SetDirty(tradeView);
            EditorUtility.SetDirty(hud);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);

            string message = added
                ? $"Added trade routes to '{map.gameObject.scene.name}'. Save the scene to keep them."
                : $"'{map.gameObject.scene.name}' already draws trade routes; its references were set again.";
            Debug.Log(message);
            return message;
        }

        /// <summary>
        /// Finds the asset holding what can be researched, built and raised, creating it from the
        /// game's own rules if need be. An asset that is already there is left as it is, since it may
        /// have been edited, with two exceptions: one saved before there were units is given the
        /// game's own, because a game with none can't be played, and one saved before there were
        /// resources is given those, with the building that raises what a province yields.
        /// </summary>
        [MenuItem("GrandStrat/Rules/Create Game Rules Asset", priority = 40)]
        public static GameRules EnsureRules()
        {
            var rules = AssetDatabase.LoadAssetAtPath<GameRules>(RulesPath);
            if (rules != null)
            {
                bool changed = DefaultRules.AddMissingUnits(rules.Rules) > 0;
                changed |= DefaultRules.AddMissingResources(rules.Rules);
                if (changed)
                {
                    EditorUtility.SetDirty(rules);
                    AssetDatabase.SaveAssetIfDirty(rules);
                }

                return rules;
            }

            rules = ScriptableObject.CreateInstance<GameRules>();
            rules.ResetToDefaults();
            Directory.CreateDirectory(Path.GetDirectoryName(RulesPath));
            AssetDatabase.CreateAsset(rules, RulesPath);
            AssetDatabase.SaveAssetIfDirty(rules);
            return rules;
        }

        /// <summary>Finds the map style asset, creating it if need be, and gives it any shader it is missing.</summary>
        public static MapStyle EnsureStyle()
        {
            var style = AssetDatabase.LoadAssetAtPath<MapStyle>(StylePath);
            if (style == null)
            {
                style = ScriptableObject.CreateInstance<MapStyle>();
                Directory.CreateDirectory(Path.GetDirectoryName(StylePath));
                AssetDatabase.CreateAsset(style, StylePath);
            }

            if (style.fillShader == null) style.fillShader = RequireShader(FillShaderName);
            if (style.lineShader == null) style.lineShader = RequireShader(LineShaderName);
            if (style.pointShader == null) style.pointShader = RequireShader(PointShaderName);
            EditorUtility.SetDirty(style);
            AssetDatabase.SaveAssetIfDirty(style);
            return style;
        }

        static Shader RequireShader(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new FileNotFoundException($"Shader '{shaderName}' is missing or failed to compile.");
            return shader;
        }

        static PanelSettings EnsurePanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            }

            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (theme == null) throw new FileNotFoundException("The UI theme is missing.", ThemePath);

            settings.themeStyleSheet = theme;
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            return settings;
        }
    }
}
