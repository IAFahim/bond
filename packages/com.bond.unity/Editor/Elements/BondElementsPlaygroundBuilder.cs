using System.Collections.Generic;
using System.IO;
using Bond.Elements;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Bond.Unity.Elements.Editor
{
    public static class BondElementsPlaygroundBuilder
    {
        public const string DataFolder = "Packages/com.bond.unity/Runtime/Elements/Data/";
        public const string Folder = "Assets/BondElements";
        public const string ScenePath = Folder + "/ElementsPlayground.unity";
        public const string MaterialsPath = Folder + "/ElementsMaterials.asset";
        public const string TuningPath = Folder + "/ElementsTuning.asset";
        public const string LookPath = Folder + "/ElementsLook.mat";
        public const string OverlayPath = Folder + "/ElementsOverlay.mat";

        static readonly Dictionary<string, Color> Looks = new Dictionary<string, Color>
        {
            { "grass", new Color(0.35f, 0.6f, 0.2f) },
            { "wood", new Color(0.55f, 0.35f, 0.18f) },
            { "cloth", new Color(0.85f, 0.8f, 0.7f) },
            { "metal", new Color(0.62f, 0.64f, 0.68f) },
            { "stone", new Color(0.5f, 0.5f, 0.5f) },
            { "ice", new Color(0.82f, 0.93f, 1f) },
            { "water", new Color(0.15f, 0.35f, 0.75f) },
        };

        [MenuItem("Bond/Elements/Build Elements Playground")]
        public static void BuildFromMenu()
        {
            Scene scene = Build();
            if (scene.IsValid()) Debug.Log("Elements playground ready at " + ScenePath + ". Press Play: the torch lights at frame 10, the strike hits the fence at frame 400.");
        }

        public static void BuildForBatch()
        {
            Build();
            AssetDatabase.SaveAssets();
        }

        public static Scene Build()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "BondElements");
            if (File.Exists(ScenePath))
            {
                Debug.Log(ScenePath + " already exists, so it is opened, not rebuilt. Delete it to rebuild it from scene.json.");
                return EditorSceneManager.OpenScene(ScenePath);
            }

            TextAsset law = Data("elements.sv.json");
            TextAsset materialsJson = Data("materials.json");
            TextAsset glueJson = Data("glue.json");
            TextAsset sceneJson = Data("scene.json");
            if (law == null || materialsJson == null || glueJson == null || sceneJson == null) return default;

            BondElementsMaterials materials = AssetDatabase.LoadAssetAtPath<BondElementsMaterials>(MaterialsPath);
            if (materials == null)
            {
                materials = ScriptableObject.CreateInstance<BondElementsMaterials>();
                materials.Fill(ElementsJson.Materials(materialsJson.text), Looks);
                AssetDatabase.CreateAsset(materials, MaterialsPath);
            }

            BondElementsTuning tuning = AssetDatabase.LoadAssetAtPath<BondElementsTuning>(TuningPath);
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<BondElementsTuning>();
                tuning.Fill(ElementsJson.Tuning(glueJson.text));
                AssetDatabase.CreateAsset(tuning, TuningPath);
            }

            Material look = LoadOrCreate(LookPath, false);
            Material overlay = LoadOrCreate(OverlayPath, true);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            ElementsScene layout = ElementsJson.Scene(sceneJson.text);
            Camera camera = Camera.main;
            if (camera != null)
            {
                camera.transform.position = new Vector3(layout.GridX + layout.GridSize * 0.4f, layout.GridSize * 0.55f, layout.GridZ + layout.GridSize * 0.05f);
                camera.transform.LookAt(new Vector3(layout.GridX + layout.GridSize * 0.4f, 0f, layout.GridZ + layout.GridSize * 0.45f));
            }

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(layout.GridX + layout.GridSize * 0.5f, 0f, layout.GridZ + layout.GridSize * 0.5f);
            ground.transform.localScale = new Vector3(layout.GridSize * 0.1f, 1f, layout.GridSize * 0.1f);
            Object.DestroyImmediate(ground.GetComponent<Collider>());

            var root = new GameObject("Elements Stage");
            root.SetActive(false);
            BondElementsStage stage = root.AddComponent<BondElementsStage>();
            stage.Law = law;
            stage.Materials = materials;
            stage.Tuning = tuning;
            stage.Load(layout, look, overlay);
            root.SetActive(true);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeObject = root;
            return scene;
        }

        static TextAsset Data(string file)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(DataFolder + file);
            if (asset == null) Debug.LogError("Elements playground: " + DataFolder + file + " is missing; run bond's eng/unity-sync.sh sync.");
            return asset;
        }

        static Material LoadOrCreate(string path, bool transparent)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            Shader shader = transparent
                ? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent")
                : Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader);
            if (transparent && m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
