using System;
using System.IO;
using Bond.Unity.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Bond.Unity.SvLego.Editor
{
    public static class BondSvPlaygroundBuilder
    {
        public const string OutputFolder = "Assets/BondSvPlayground";
        public const string SettingsFolder = OutputFolder + "/Settings";
        public const string ScenePath = OutputFolder + "/BondSvPlayground.unity";
        public const string WorldSettingsPath = SettingsFolder + "/BondSvLegoWorld.asset";
        public const string LookPath = SettingsFolder + "/BondSvLegoLook.asset";
        public const string WordsFolder = "Assets/BondSvPlaygroundWords";
        public const string WordsScenePath = WordsFolder + "/BondSvPlaygroundWords.unity";
        public const string NeedleSettingsPath = WordsFolder + "/BondSvLegoNeedle.asset";
        public const string PhysicsStagePath = SettingsFolder + "/BondPyStage.asset";
        const string PhysicsStage = "Bond.Unity.Sv.Py.BondPyStageSettings, Bond.Unity.Sv.Py";
        const string PackageUssPath = "Packages/com.bond.unity/Bond.Unity/UI/BondPanel.uss";
        const string NeedleComponent = "Bond.Unity.SvLego.BondSvLegoNeedle, Bond.Unity.SvLego.Needle";
        const string NeedleSettings = "Bond.Unity.SvLego.BondSvNeedleSettings, Bond.Unity.SvLego.Needle";

        [MenuItem("Bond/Build Sv Lego Playground")]
        public static void BuildBatch()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Type needleComponent = Type.GetType(NeedleComponent);
            Type needleSettings = Type.GetType(NeedleSettings);
            bool hasWords = needleComponent != null && needleSettings != null;
            string scenePath = File.Exists(ScenePath) ? null : ScenePath;
            string wordsPath = hasWords && !File.Exists(WordsScenePath) ? WordsScenePath : null;
            if (scenePath == null && wordsPath == null)
            {
                EnsurePhysicsStage();
                AssetDatabase.SaveAssets();
                BondPlaygroundBuilder.InstallDesignerGuide(OutputFolder);
                EditorSceneManager.OpenScene(hasWords && EditorSceneManager.GetActiveScene().path == WordsScenePath
                    ? WordsScenePath : ScenePath);
                return;
            }
            BuildScenes(scenePath, wordsPath, needleComponent, needleSettings);
        }

        [MenuItem("Bond/Rebuild Sv Lego Playground…")]
        static void Rebuild()
        {
            Type needleComponent = Type.GetType(NeedleComponent);
            Type needleSettings = Type.GetType(NeedleSettings);
            string[] paths = needleComponent != null && needleSettings != null
                ? BondPlaygroundBuilder.ChooseRebuildPaths(ScenePath, WordsScenePath)
                : BondPlaygroundBuilder.ChooseRebuildPaths(ScenePath);
            if (paths != null)
                BuildScenes(paths[0], paths.Length > 1 ? paths[1] : null, needleComponent, needleSettings);
        }

        [MenuItem("Bond/Edit Lego Cast Settings")]
        static void EditCastSettings()
        {
            var world = AssetDatabase.LoadAssetAtPath<BondSvLegoWorldSettings>(WorldSettingsPath);
            if (world != null) Selection.activeObject = world;
            else EditorUtility.DisplayDialog("Lego Cast Settings", "Use Bond > Rebuild Sv Lego Playground… to create the missing cast settings.", "OK");
        }

        public static void EnsureSharedAssets()
        {
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondPlayground");
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondSvPlayground");
            BondPlaygroundBuilder.EnsureFolder(OutputFolder, "Settings");
            BondPlaygroundBuilder.LoadOrCreatePanelSettings();
            LoadOrCreate(typeof(BondSvLegoWorldSettings), WorldSettingsPath);
            LoadOrCreate(typeof(BondSvLegoLook), LookPath);
            EnsurePhysicsStage();
            AssetDatabase.SaveAssets();
            BondPlaygroundBuilder.EnsureUrpIfInstalled();
        }

        static void EnsurePhysicsStage()
        {
            Type stageType = Type.GetType(PhysicsStage);
            var world = AssetDatabase.LoadAssetAtPath<BondSvLegoWorldSettings>(WorldSettingsPath);
            if (stageType == null || world == null) return;
            BondPlaygroundBuilder.EnsureFolder(OutputFolder, "Settings");
            ScriptableObject stage = LoadOrCreate(stageType, PhysicsStagePath);
            if (world.PhysicsStage != null) return;
            world.PhysicsStage = stage;
            EditorUtility.SetDirty(world);
        }

        static void BuildScenes(string scenePath, string wordsPath, Type needleComponent, Type needleSettings)
        {
            EnsureSharedAssets();
            if (scenePath != null)
            {
                BuildScene(scenePath, null);
                if (scenePath == ScenePath) BondPlaygroundBuilder.UpdateBuildSettingsScene(ScenePath);
            }
            if (wordsPath != null)
            {
                BondPlaygroundBuilder.EnsureFolder("Assets", "BondSvPlaygroundWords");
                LoadOrCreate(needleSettings, NeedleSettingsPath);
                AssetDatabase.SaveAssets();
                BuildScene(wordsPath, needleComponent);
            }

            BondPlaygroundBuilder.InstallDesignerGuide(OutputFolder);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void BuildScene(string scenePath, Type needleComponent, string worldSettingsPath = WorldSettingsPath, Action addObjects = null)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PanelSettings panelSettings = BondPlaygroundBuilder.LoadOrCreatePanelSettings();
            var worldSettings = AssetDatabase.LoadAssetAtPath<BondSvLegoWorldSettings>(worldSettingsPath);
            var look = AssetDatabase.LoadAssetAtPath<BondSvLegoLook>(LookPath);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.08f, 0.13f, 1f);
            camGo.transform.position = new Vector3(0f, 13f, -17f);
            camGo.transform.LookAt(new Vector3(0f, 1f, 0f));

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = new Vector3(2.4f, 1f, 2.4f);

            var rig = new GameObject("BondSvPlayground");
            var units = new GameObject("Units");
            units.transform.SetParent(rig.transform, false);
            var doc = rig.AddComponent<UIDocument>();
            BondPlaygroundBuilder.SetPanelSettings(doc, panelSettings);
            var playground = rig.AddComponent<BondSvLegoPlayground>();
            playground.WorldSettings = worldSettings;
            playground.Look = look;
            playground.PanelSettings = panelSettings;
            playground.Document = doc;
            playground.Style = AssetDatabase.LoadAssetAtPath<StyleSheet>(PackageUssPath);
            playground.UnitsRoot = units.transform;
            playground.Floor = floor.GetComponent<Renderer>();

            if (needleComponent != null)
            {
                Component needle = rig.AddComponent(needleComponent);
                var serialized = new SerializedObject(needle);
                serialized.FindProperty("Playground").objectReferenceValue = playground;
                serialized.FindProperty("Settings").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(NeedleSettingsPath);
                serialized.ApplyModifiedProperties();
            }

            addObjects?.Invoke();
            if (!EditorSceneManager.SaveScene(scene, scenePath))
                throw new IOException("Could not save " + scenePath);
            Debug.Log("BondSvPlaygroundBuilder: built " + scenePath + " (settings kept: " + worldSettingsPath + ", " + LookPath + ")");
        }

        public static ScriptableObject LoadOrCreate(Type type, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (existing != null && type.IsInstanceOfType(existing)) return existing;
            BondPlaygroundBuilder.RequireMissingAsset(path);
            var created = ScriptableObject.CreateInstance(type);
            AssetDatabase.CreateAsset(created, path);
            return created;
        }
    }
}
