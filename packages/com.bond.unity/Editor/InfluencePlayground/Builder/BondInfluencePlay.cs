using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Bond.Influence.Playground.Editor
{
    public static class BondInfluencePlay
    {
        [MenuItem("Bond/Play Influence Playground")]
        public static void OpenAndPlay()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(BondInfluencePlaygroundBuilder.ScenePath) && BondInfluencePlaygroundBuilder.Build() == null) return;
            EditorSceneManager.OpenScene(BondInfluencePlaygroundBuilder.ScenePath);
            EditorApplication.ExecuteMenuItem("Gi/Field Window");
            EditorApplication.delayCall += EditorApplication.EnterPlaymode;
        }
    }
}
