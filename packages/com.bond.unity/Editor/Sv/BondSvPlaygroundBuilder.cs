using System;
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
        const string PackageUssPath = "Packages/com.bond.unity/Runtime/UI/BondPanel.uss";
        const string NeedleComponent = "Bond.Unity.SvLego.BondSvLegoNeedle, Bond.Unity.SvLego.Needle";
        const string NeedleSettings = "Bond.Unity.SvLego.BondSvNeedleSettings, Bond.Unity.SvLego.Needle";

        [MenuItem("Bond/Build Sv Lego Playground")]
        public static void BuildBatch()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondPlayground");
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondSvPlayground");
            BondPlaygroundBuilder.EnsureFolder(OutputFolder, "Settings");
            BondPlaygroundBuilder.LoadOrCreatePanelSettings();
            LoadOrCreate(typeof(BondSvLegoWorldSettings), WorldSettingsPath);
            LoadOrCreate(typeof(BondSvLegoLook), LookPath);
            AssetDatabase.SaveAssets();
            BondPlaygroundBuilder.EnsureUrpIfInstalled();

            BuildScene(ScenePath, null);
            BondPlaygroundBuilder.UpdateBuildSettingsScene(ScenePath);

            Type needleComponent = Type.GetType(NeedleComponent);
            Type needleSettings = Type.GetType(NeedleSettings);
            if (needleComponent != null && needleSettings != null)
            {
                BondPlaygroundBuilder.EnsureFolder("Assets", "BondSvPlaygroundWords");
                LoadOrCreate(needleSettings, NeedleSettingsPath);
                AssetDatabase.SaveAssets();
                BuildScene(WordsScenePath, needleComponent);
                Debug.Log("BondSvPlaygroundBuilder: Needle is installed, built " + WordsScenePath + " (words box; not in git)");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("BondSvPlaygroundBuilder: built " + ScenePath + " (settings kept: " + WorldSettingsPath + ", " + LookPath + ")");
        }

        static void BuildScene(string scenePath, Type needleComponent)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PanelSettings panelSettings = BondPlaygroundBuilder.LoadOrCreatePanelSettings();
            var worldSettings = AssetDatabase.LoadAssetAtPath<BondSvLegoWorldSettings>(WorldSettingsPath);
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
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        static ScriptableObject LoadOrCreate(Type type, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (existing != null) return existing;
            var created = ScriptableObject.CreateInstance(type);
            AssetDatabase.CreateAsset(created, path);
            return created;
        }
    }
}
