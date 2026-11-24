using System.IO;
using Bond.Unity.Timeline;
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

            // Bind timeline track to controller
            foreach (var output in timeline.outputs)
            {
                if (output.sourceObject is BondCommandTrack)
                    director.SetGenericBinding(output.sourceObject, controller);
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            UpdateBuildSettingsScene(ScenePath);
            AssetDatabase.Refresh();

            Debug.Log("BondPlaygroundBuilder: Built scene and assets OK");
        }

        private static BondPlaygroundConfig LoadOrCreateConfig()
        {
            var existing = AssetDatabase.LoadAssetAtPath<BondPlaygroundConfig>(ConfigPath);
            if (existing != null) return existing;
            var created = BondPlaygroundConfig.CreateRuntimeDefault();
            AssetDatabase.CreateAsset(created, ConfigPath);
            return created;
        }

        private static BondPresetLibrary LoadOrCreatePresets()
        {
            var existing = AssetDatabase.LoadAssetAtPath<BondPresetLibrary>(PresetsPath);
            if (existing != null) return existing;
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
            doc.panelSettings = panelSettings;
            var so = new SerializedObject(doc);
            so.FindProperty("m_PanelSettings").objectReferenceValue = panelSettings;
            so.ApplyModifiedPropertiesWithoutUndo();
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
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (timeline != null) return timeline;

            timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, TimelinePath);

            var track = timeline.CreateTrack<BondCommandTrack>(null, "Bond Showcase Commands");

            AddClip(track, 0.2, 0.8, "Shield Boost", PresetActionKind.Command, "fireball_barrage", BondArenaIds.VerbShield, Who.Me, 80, 120);
            AddClip(track, 1.2, 1.0, "Arm Reactive Thorns", PresetActionKind.Rule, "reactive_thorns", 0, Who.Me, 0, 0,
                "WHEN input Hit THEN Thorns 35 for 180 frames");
            AddClip(track, 2.5, 0.8, "Fireball Barrage", PresetActionKind.Command, "fireball_barrage", BondArenaIds.VerbDamagePulse, Who.Set, 45, 0);
            AddClip(track, 4.0, 1.5, "Slow-Mo Surge", PresetActionKind.Command, "slowmo_timeline", BondArenaIds.VerbSlowMo, Who.Me, 250, 120);

            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void AddClip(BondCommandTrack track, double start, double duration, string displayName,
            PresetActionKind kind, string presetId, ushort verb, Who who, int amount, int frames, string ruleText = "")
        {
            TimelineClip clip = track.CreateClip<BondCommandClip>();
            clip.displayName = displayName;
            clip.start = start;
            clip.duration = duration;
            var asset = (BondCommandClip)clip.asset;
            asset.ActionKind = kind;
            asset.PresetId = presetId;
            asset.Verb = verb;
            asset.TargetWho = who;
            asset.Amount = amount;
            asset.DurationFrames = frames;
            asset.ConfidenceBp = 10000;
            asset.RuleText = ruleText;
            EditorUtility.SetDirty(asset);
        }

        public static void EnsureFolder(string parent, string folderName)
        {
            string full = Path.Combine(parent, folderName);
            if (!AssetDatabase.IsValidFolder(full))
                AssetDatabase.CreateFolder(parent, folderName);
        }

        public static void UpdateBuildSettingsScene(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < scenes.Length; i++)
            {
                if (scenes[i].path == scenePath)
                {
                    scenes[i].enabled = true;
                    EditorBuildSettings.scenes = scenes;
                    return;
                }
            }
            var next = new EditorBuildSettingsScene[scenes.Length + 1];
            scenes.CopyTo(next, 0);
            next[scenes.Length] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = next;
        }
    }
}
