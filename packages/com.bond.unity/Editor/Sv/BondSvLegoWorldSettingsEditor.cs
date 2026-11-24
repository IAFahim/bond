using UnityEditor;

namespace Bond.Unity.SvLego.Editor
{
    [CustomEditor(typeof(BondSvLegoWorldSettings))]
    public sealed class BondSvLegoWorldSettingsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var settings = (BondSvLegoWorldSettings)target;
            foreach (string problem in settings.Problems()) EditorGUILayout.HelpBox(problem, MessageType.Warning);
            EditorGUILayout.HelpBox("A change here shows the next time the world starts: press Reset in the HUD, or Play again.", MessageType.Info);
            DrawDefaultInspector();
        }
    }
}
