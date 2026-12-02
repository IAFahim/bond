using Bond.Unity.Editor;
using UnityEditor;

namespace Bond.Influence.Playground.Editor
{
    public static class BondInfluencePlayerBuild
    {
        public static void BuildLinux() =>
            BondPlayerBuild.BuildScene(BuildTarget.StandaloneLinux64, BondInfluencePlaygroundBuilder.ScenePath, () => BondInfluencePlaygroundBuilder.Build());
    }
}
