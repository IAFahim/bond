using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Bond.Unity.Editor
{
    /// <summary>
    /// Builds the playground scene as a standalone player from batch mode:
    /// <c>Unity -batchmode -nographics -quit -projectPath P -executeMethod Bond.Unity.Editor.BondPlayerBuild.BuildLinux -bondBuildOut /abs/BondPlayground.x86_64</c>.
    /// Run the result with <c>-batchmode -nographics -bondSmokeFrames 600 -logFile /abs/p.log</c>
    /// (see <see cref="BondPlayerSmoke"/>).
    /// </summary>
    public static class BondPlayerBuild
    {
        public const string OutArg = "-bondBuildOut";
        public const string BackendArg = "-bondBackend";

        public static void BuildLinux() => BuildScene(BuildTarget.StandaloneLinux64, BondPlaygroundBuilder.ScenePath, BondPlaygroundBuilder.BuildBatch);

        public static void BuildScene(BuildTarget target, string scenePath, Action buildSceneWhenMissing)
        {
            string outPath = ArgValue(OutArg);
            if (string.IsNullOrEmpty(outPath))
            {
                Debug.LogError($"BondPlayerBuild: pass {OutArg} /abs/path/to/executable");
                EditorApplication.Exit(1);
                return;
            }
            if (!System.IO.File.Exists(scenePath))
                buildSceneWhenMissing();

            var backend = ArgValue(BackendArg) == "il2cpp" ? ScriptingImplementation.IL2CPP : ScriptingImplementation.CoreCLR;
            var backendBefore = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, backend);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = outPath,
                target = target,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"BOND_BUILD result={s.result} backend={PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone)} errors={s.totalErrors} warnings={s.totalWarnings} bytes={s.totalSize} out={outPath}");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, backendBefore);
            AssetDatabase.SaveAssets();
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static string ArgValue(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
