using Bond.Unity.Editor;
using UnityEditor;

namespace Bond.Unity.SvLego.Editor
{
    public static class BondSvPlayerBuild
    {
        public static void BuildLinux() =>
            BondPlayerBuild.BuildScene(BuildTarget.StandaloneLinux64, BondSvPlaygroundBuilder.ScenePath, BondSvPlaygroundBuilder.BuildBatch);
    }
}
