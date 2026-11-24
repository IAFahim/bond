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
        public static void EnsureUrp()
        {
            if (HasARenderPipeline()) return;
            if (!AssetDatabase.IsValidFolder("Assets/BondPlayground")) AssetDatabase.CreateFolder("Assets", "BondPlayground");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/BondPlayground", "URP");

            string pipelinePath = Folder + "/BondUrp.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, Folder + "/BondUrpRenderer.asset");
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }
            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(current, false);
            AssetDatabase.SaveAssets();
            Debug.Log("BondUrpSetup: the project now renders through " + pipelinePath);
        }

        public static bool HasARenderPipeline()
        {
            if (GraphicsSettings.defaultRenderPipeline != null) return true;
            for (int level = 0; level < QualitySettings.names.Length; level++)
                if (QualitySettings.GetRenderPipelineAssetAt(level) != null) return true;
            return false;
        }
    }
}
