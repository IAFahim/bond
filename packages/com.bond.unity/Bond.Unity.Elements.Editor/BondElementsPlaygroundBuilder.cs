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
        public const string DataFolder = "Packages/com.bond.unity/Bond.Unity.Elements/Data/";
        public const string Folder = "Assets/BondElements";
        public const string ScenePath = Folder + "/ElementsPlayground.unity";
        public const string MaterialsPath = Folder + "/ElementsMaterials.asset";
        public const string TuningPath = Folder + "/ElementsTuning.asset";
        public const string LookPath = Folder + "/ElementsLook.mat";
        public const string OverlayPath = Folder + "/ElementsOverlay.mat";
        public const string PresentationPath = Folder + "/ElementsPresentation.asset";
        public const string WorldPath = Folder + "/ElementsWorld.asset";
        public const string AppearancePath = "Packages/com.bond.unity/Bond.Unity.Elements/appearance.json";

        [System.Serializable]
        sealed class PaletteEntry
        {
            public string Name = string.Empty;
            public Color Color = default;
        }

        [System.Serializable]
        sealed class Defaults
        {
            public Vector3 CameraPosition = default;
            public Vector3 CameraAim = default;
            public PaletteEntry[] Palette = System.Array.Empty<PaletteEntry>();
        }

        [MenuItem("Bond/Elements/Build Elements Playground")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = Build();
            if (scene.IsValid()) Debug.Log("Elements playground ready at " + ScenePath + ". Press Play to run the script in ElementsWorld.");
        }

        public static void BuildForBatch()
        {
            if (!Build().IsValid()) throw new System.InvalidOperationException("Failed to build the Elements playground");
            AssetDatabase.SaveAssets();
        }

        public static Scene Build()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "BondElements");
            if (File.Exists(ScenePath))
            {
                Debug.Log(ScenePath + " already exists. Opening the saved scene.");
                return EditorSceneManager.OpenScene(ScenePath);
            }

            TextAsset materialsJson = Data("materials.json");
            TextAsset glueJson = Data("glue.json");
            TextAsset sceneJson = Data("scene.json");
            TextAsset appearance = AssetDatabase.LoadAssetAtPath<TextAsset>(AppearancePath);
            if (appearance == null) throw new FileNotFoundException("Missing Elements appearance", AppearancePath);
            if (materialsJson == null || glueJson == null || sceneJson == null) return default;

            ElementsScene layout = ElementsJson.Scene(sceneJson.text);
            Defaults defaults = JsonUtility.FromJson<Defaults>(appearance.text);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            TextAsset law = Data("elements.sv.json");
            if (law == null) return default;
            BondElementsWorld world = AssetDatabase.LoadAssetAtPath<BondElementsWorld>(WorldPath);
            if (world == null)
            {
                world = ScriptableObject.CreateInstance<BondElementsWorld>();
                world.Fill(layout);
                AssetDatabase.CreateAsset(world, WorldPath);
            }

            BondElementsPresentation presentation = AssetDatabase.LoadAssetAtPath<BondElementsPresentation>(PresentationPath);
            if (presentation == null)
            {
                presentation = ScriptableObject.CreateInstance<BondElementsPresentation>();
                JsonUtility.FromJsonOverwrite(appearance.text, presentation);
                AssetDatabase.CreateAsset(presentation, PresentationPath);
            }

            BondElementsMaterials materials = AssetDatabase.LoadAssetAtPath<BondElementsMaterials>(MaterialsPath);
            if (materials == null)
            {
                materials = ScriptableObject.CreateInstance<BondElementsMaterials>();
                var looks = new Dictionary<string, Color>();
                foreach (PaletteEntry entry in defaults.Palette) looks.Add(entry.Name, entry.Color);
                materials.Fill(ElementsJson.Materials(materialsJson.text), looks);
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

            Camera camera = Camera.main;
            if (camera == null) throw new System.InvalidOperationException("The new playground scene needs a main camera");
            camera.transform.position = defaults.CameraPosition;
            camera.transform.LookAt(defaults.CameraAim);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(world.GridX + world.GridSize * 0.5f, 0f, world.GridZ + world.GridSize * 0.5f);
            ground.transform.localScale = new Vector3(world.GroundHalfSize / 5f, 1f, world.GroundHalfSize / 5f);
            ground.GetComponent<Renderer>().sharedMaterial = look;
            Object.DestroyImmediate(ground.GetComponent<Collider>());

            var root = new GameObject("Elements Stage");
            root.SetActive(false);
            BondElementsStage stage = root.AddComponent<BondElementsStage>();
            stage.Law = law;
            stage.Materials = materials;
            stage.Tuning = tuning;
            stage.World = world;
            stage.Presentation = presentation;
            stage.Load(layout, look, overlay);
            root.SetActive(true);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save " + ScenePath);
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
            if (shader == null) throw new System.InvalidOperationException("Install URP to build the Elements playground materials");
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
