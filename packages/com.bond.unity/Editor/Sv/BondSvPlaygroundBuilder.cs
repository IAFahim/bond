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
        const string PackageUssPath = "Packages/com.bond.unity/Runtime/UI/BondPanel.uss";

        [MenuItem("Bond/Build Sv Lego Playground")]
        public static void BuildBatch()
        {
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondPlayground");
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondSvPlayground");
            BondPlaygroundBuilder.EnsureFolder(OutputFolder, "Settings");
            BondPlaygroundBuilder.LoadOrCreatePanelSettings();
            LoadOrCreate<BondSvLegoWorldSettings>(WorldSettingsPath);
            LoadOrCreate<BondSvLegoLook>(LookPath);
            AssetDatabase.SaveAssets();
            BondPlaygroundBuilder.EnsureUrpIfInstalled();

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

            EditorSceneManager.SaveScene(scene, ScenePath);
            BondPlaygroundBuilder.UpdateBuildSettingsScene(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("BondSvPlaygroundBuilder: built " + ScenePath + " (settings kept: " + WorldSettingsPath + ", " + LookPath + ")");
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }
    }
}
