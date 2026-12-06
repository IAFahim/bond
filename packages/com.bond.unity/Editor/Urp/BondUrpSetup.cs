using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Bond.Unity.Editor.Urp
{
    /// <summary>
    /// Makes the project render through URP when it has no render pipeline yet. A project made with
    /// -createProject is Built-in, and in Unity 7 its cameras drew nothing in the playgrounds, not even the
    /// clear colour. The playground builders call this; it never replaces a pipeline the project already has.
    /// </summary>
    public static class BondUrpSetup
    {
        public const string Folder = "Assets/BondPlayground/URP";

        [MenuItem("Bond/Set Up URP for the Playgrounds")]
        static void SetUpFromMenu()
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset)
                Debug.Log("The active quality level already uses URP.");
            else
                EnsureUrp();
        }

        public static void EnsureUrp()
        {
            var active = GraphicsSettings.currentRenderPipeline;
            if (active is UniversalRenderPipelineAsset) return;
            if (active != null)
            {
                Debug.LogWarning("The active quality level uses " + active.name +
                    ". Assign a URP asset in Project Settings > Quality.");
                return;
            }
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(level) == null) continue;
                Debug.LogWarning("The active quality level has no URP asset. Assign one in Project Settings > Quality.");
                return;
            }

            if (!AssetDatabase.IsValidFolder("Assets/BondPlayground")) AssetDatabase.CreateFolder("Assets", "BondPlayground");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/BondPlayground", "URP");

            string pipelinePath = Folder + "/BondUrp.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                if (File.Exists(pipelinePath)) throw new IOException("Could not load the existing asset at " + pipelinePath + ".");
                string rendererPath = Folder + "/BondUrpRenderer.asset";
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
                if (renderer == null)
                {
                    if (File.Exists(rendererPath)) throw new IOException("Could not load the existing asset at " + rendererPath + ".");
                    renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(renderer, rendererPath);
                }
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }
            Undo.RecordObjects(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset"), "Set Up URP for Bond");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            AssetDatabase.SaveAssets();
            Debug.Log("BondUrpSetup: the project now renders through " + pipelinePath);
        }

        public static bool HasARenderPipeline()
        {
            return GraphicsSettings.currentRenderPipeline != null;
        }
    }
}
