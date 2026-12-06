using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace Bond.Unity.Editor
{
    public static class BondPlaygroundBuilder
    {
        public const string OutputFolder = "Assets/BondPlayground";
        public const string ConfigPath = OutputFolder + "/BondPlaygroundConfig.asset";
        public const string PresetsPath = OutputFolder + "/BondPresetLibrary.asset";
        public const string TimelinePath = OutputFolder + "/BondShowcaseTimeline.playable";
        public const string PanelSettingsPath = OutputFolder + "/BondPanelSettings.asset";
        public const string ScenePath = OutputFolder + "/BondPlayground.unity";

        private const string PackageUxmlPath = "Packages/com.bond.unity/Runtime/UI/BondPanel.uxml";
        private const string PackageUssPath = "Packages/com.bond.unity/Runtime/UI/BondPanel.uss";

        [MenuItem("Bond/Build Playground Scene")]
        public static void BuildBatch()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (File.Exists(ScenePath))
            {
                EditorSceneManager.OpenScene(ScenePath);
                return;
            }
            BuildScene(ScenePath);
        }

        [MenuItem("Bond/Rebuild Playground Scene…")]
        static void Rebuild()
        {
            string[] paths = ChooseRebuildPaths(ScenePath);
            if (paths != null) BuildScene(paths[0]);
        }

        public static string[] ChooseRebuildPaths(params string[] scenePaths)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;

            var existing = System.Array.FindAll(scenePaths, File.Exists);
            if (existing.Length == 0) return scenePaths;
            if (Application.isBatchMode) return null;

            int choice = EditorUtility.DisplayDialogComplex("Rebuild generated scenes?",
                "Saved scene edits will be replaced in the following scenes.\n\n" + string.Join("\n", existing) +
                "\n\nSave a Copy builds separate scenes alongside these files.",
                "Rebuild", "Cancel", "Save a Copy");
            if (choice == 0) return scenePaths;
            if (choice == 1) return null;
            return System.Array.ConvertAll(scenePaths, path => AssetDatabase.GenerateUniqueAssetPath(
                Path.GetDirectoryName(path).Replace('\\', '/') + "/" + Path.GetFileNameWithoutExtension(path) + " Copy.unity"));
        }

        static void BuildScene(string scenePath)
        {
            EnsureFolder("Assets", "BondPlayground");

            LoadOrCreateConfig();
            LoadOrCreatePresets();
            LoadOrCreatePanelSettings();
            EnsureUrpIfInstalled();
            CreateOrUpdateShowcaseTimeline();
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var config = AssetDatabase.LoadAssetAtPath<BondPlaygroundConfig>(ConfigPath);
            var presets = AssetDatabase.LoadAssetAtPath<BondPresetLibrary>(PresetsPath);
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);

            // Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.08f, 0.13f, 1f);
            camGo.transform.position = new Vector3(0f, 16f, -18f);
            camGo.transform.LookAt(Vector3.zero);

            // Light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            // Arena Floor
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "ArenaFloor";
            floor.transform.position = new Vector3(0f, -0.25f, 0f);
            floor.transform.localScale = new Vector3(26f, 0.5f, 26f);
            var floorRenderer = floor.GetComponent<Renderer>();
            if (floorRenderer != null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                string matPath = OutputFolder + "/ArenaFloorMat.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null && lit != null)
                {
                    RequireMissingAsset(matPath);
                    mat = new Material(lit);
                    mat.name = "ArenaFloorMat";
                    mat.color = new Color(0.11f, 0.14f, 0.21f, 1f);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                if (mat != null) floorRenderer.sharedMaterial = mat;
            }

            // Lockstep + Timeline + HUD Rig
            var rigGo = new GameObject("BondPlaygroundRig");
            var unitsRoot = new GameObject("ArenaUnits");
            unitsRoot.transform.SetParent(rigGo.transform, false);

            var director = rigGo.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = true;
            director.extrapolationMode = DirectorWrapMode.Loop;

            var uiDoc = rigGo.AddComponent<UIDocument>();
            SetPanelSettings(uiDoc, panelSettings);
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PackageUxmlPath);
            var uss = AssetDatabase.LoadAssetAtPath<StyleSheet>(PackageUssPath);
            if (uxml != null) uiDoc.visualTreeAsset = uxml;

            var panel = rigGo.AddComponent<BondPanelController>();
            panel.Document = uiDoc;
            panel.PanelSettings = panelSettings;
            panel.UxmlAsset = uxml;
            panel.StyleAsset = uss;

            var controller = rigGo.AddComponent<BondLockstepController>();
            controller.Config = config;
            controller.Presets = presets;
            controller.Director = director;
            controller.Panel = panel;
            controller.UnitsVisualRoot = unitsRoot.transform;
            controller.AutoStepInPlayMode = true;
            controller.UseEcsSimulation = true;
            panel.Controller = controller;

            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, scenePath))
                throw new IOException("Could not save " + scenePath);
            if (scenePath == ScenePath) UpdateBuildSettingsScene(ScenePath);
            AssetDatabase.Refresh();

            Debug.Log("BondPlaygroundBuilder: Built scene and assets OK");
        }

        private static BondPlaygroundConfig LoadOrCreateConfig()
        {
            var existing = AssetDatabase.LoadAssetAtPath<BondPlaygroundConfig>(ConfigPath);
            if (existing != null) return existing;
            RequireMissingAsset(ConfigPath);
            var created = BondPlaygroundConfig.CreateRuntimeDefault();
            AssetDatabase.CreateAsset(created, ConfigPath);
            return created;
        }

        private static BondPresetLibrary LoadOrCreatePresets()
        {
            var existing = AssetDatabase.LoadAssetAtPath<BondPresetLibrary>(PresetsPath);
            if (existing != null) return existing;
            RequireMissingAsset(PresetsPath);
            var created = BondPresetLibrary.CreateRuntimeDefault();
            AssetDatabase.CreateAsset(created, PresetsPath);
            return created;
        }

        /// <summary>
        /// Assigns a UIDocument's panel settings so that it is saved with the scene. In a batch build the plain
        /// property setter left m_PanelSettings empty in the saved scene, and a document with no panel settings
        /// draws nothing; writing the serialized field does stick.
        /// </summary>
        public static void SetPanelSettings(UIDocument doc, PanelSettings panelSettings)
        {
            Undo.RecordObject(doc, "Assign Bond Panel Settings");
            doc.panelSettings = panelSettings;
            var so = new SerializedObject(doc);
            so.FindProperty("m_PanelSettings").objectReferenceValue = panelSettings;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(doc);
        }

        /// <summary>Sets up URP when the project has it installed but no pipeline yet (Bond.Unity.Editor.Urp compiles only with URP).</summary>
        public static void EnsureUrpIfInstalled()
        {
            var setup = System.Type.GetType("Bond.Unity.Editor.Urp.BondUrpSetup, Bond.Unity.Editor.Urp");
            setup?.GetMethod("EnsureUrp")?.Invoke(null, null);
        }

        public static PanelSettings LoadOrCreatePanelSettings()
        {
            var existing = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (existing != null) return existing;
            RequireMissingAsset(PanelSettingsPath);
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            AssetDatabase.CreateAsset(ps, PanelSettingsPath);
            return ps;
        }

        private static TimelineAsset CreateOrUpdateShowcaseTimeline()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (existing != null) return existing;
            if (File.Exists(TimelinePath))
                throw new IOException("The showcase Timeline could not be loaded at " + TimelinePath + ".");

            var builder = System.Type.GetType("Bond.Unity.Timeline.Editor.BondShowcaseTimelineBuilder, Bond.Unity.Timeline.Editor");
            if (builder != null)
            {
                var built = builder.GetMethod("CreateOrUpdate")?.Invoke(null, new object[] { TimelinePath }) as TimelineAsset;
                if (built != null) return built;
            }

            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, TimelinePath);
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        public static void EnsureFolder(string parent, string folderName)
        {
            string full = Path.Combine(parent, folderName);
            if (!AssetDatabase.IsValidFolder(full))
                AssetDatabase.CreateFolder(parent, folderName);
        }

        public static void RequireMissingAsset(string path)
        {
            if (File.Exists(path)) throw new IOException("Could not load the existing asset at " + path + ".");
        }

        public static void InstallDesignerGuide(string folder)
        {
            const string file = "Designer Guide.md";
            string destination = Path.Combine(folder, file);
            if (File.Exists(destination) || File.Exists(Path.Combine(folder, "README.md"))) return;

            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BondPlaygroundBuilder).Assembly);
            if (package == null) return;
            string source = Path.Combine(package.resolvedPath, "..", "..", "unity", "BondPlayground", folder, file);
            if (!File.Exists(source)) return;
            File.Copy(source, destination);
            AssetDatabase.ImportAsset(folder + "/" + file);
        }

        public static void UpdateBuildSettingsScene(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < scenes.Length; i++)
                if (scenes[i].path == scenePath) return;

            var next = new EditorBuildSettingsScene[scenes.Length + 1];
            scenes.CopyTo(next, 0);
            next[scenes.Length] = new EditorBuildSettingsScene(scenePath, true);
            Undo.RecordObjects(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/EditorBuildSettings.asset"), "Add Bond Scene to Build Settings");
            EditorBuildSettings.scenes = next;
        }
    }
}
