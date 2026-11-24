#if !BOND_SV_UNITY
using UnityEditor;
using UnityEngine;

namespace Bond.Unity.Editor
{
    public static class BondSvMissing
    {
        public const string Explanation =
            "The sv playground needs sv's Unity packages, and this project does not have them.\n\n" +
            "Add com.sv.engine and com.sv.unity.v4 to Packages/manifest.json, at the sv commit in bond's eng/siblings.lock. " +
            "bond's own project, unity/BondPlayground, already has them: open that project instead, or copy its three Bond and sv lines.";

        [MenuItem("Bond/Build Sv Lego Playground")]
        public static void ExplainWhatIsMissing()
        {
            Debug.LogWarning("Bond: " + Explanation);
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("Bond: sv is not installed", Explanation, "OK");
        }
    }
}
#endif
