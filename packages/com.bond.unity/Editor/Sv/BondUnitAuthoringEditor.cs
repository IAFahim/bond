using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;

namespace Bond.Unity.SvLego.Editor
{
    [CustomEditor(typeof(BondUnitAuthoring))]
    public sealed class BondUnitAuthoringEditor : UnityEditor.Editor
    {
        public static List<string> Problems(BondUnitAuthoring unit)
        {
            var problems = new List<string>();
            if (unit.WorldSettings == null) problems.Add("Assign World Settings: the asset the playground uses. Its cast is the list of units to pick from.");
            else if (unit.Unit < 0 || unit.Unit >= unit.WorldSettings.Cast.Count) problems.Add("Unit " + unit.Unit + " is not in the cast. Pick a unit from the list.");
            if (!unit.TryGetComponent(out PlayableDirector director)) problems.Add("Add a Playable Director with a timeline (Create > Tl > Timeline), so rules have something to play.");
            else if (director.playableAsset == null) problems.Add("The Playable Director has no Playable: give it a timeline (Create > Tl > Timeline).");
            if (!EditorUtility.IsPersistent(unit) && unit.gameObject.scene.IsValid() && !unit.gameObject.scene.isSubScene)
                problems.Add("This object is not in a SubScene, so it will not be in the game world. Right-click it and choose New Sub Scene > From Selection.");
            return problems;
        }

        public static string[] CastNames(BondSvLegoWorldSettings settings)
        {
            var names = new string[settings.Cast.Count];
            for (int i = 0; i < names.Length; i++) names[i] = i + "  " + settings.Cast[i].ShownName;
            return names;
        }

        public override void OnInspectorGUI()
        {
            var unit = (BondUnitAuthoring)target;
            foreach (string problem in Problems(unit)) EditorGUILayout.HelpBox(problem, MessageType.Warning);
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(BondUnitAuthoring.WorldSettings)));
            SerializedProperty index = serializedObject.FindProperty(nameof(BondUnitAuthoring.Unit));
            if (unit.WorldSettings == null || index.hasMultipleDifferentValues) EditorGUILayout.PropertyField(index);
            else
            {
                Rect line = EditorGUILayout.GetControlRect();
                GUIContent label = EditorGUI.BeginProperty(line, new GUIContent("Unit", "The unit of the cast this object is"), index);
                EditorGUI.BeginChangeCheck();
                int picked = EditorGUI.Popup(line, label.text, index.intValue, CastNames(unit.WorldSettings));
                if (EditorGUI.EndChangeCheck()) index.intValue = picked;
                EditorGUI.EndProperty();
            }
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.HelpBox("Rules play this object's timelines by their asset names, for example: play_tl Retreat. Its Playable and its Also Plays list are the ones it knows.", MessageType.Info);
        }
    }
}
