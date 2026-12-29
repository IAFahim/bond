using UnityEditor;

namespace Bond.Unity.Timeline.Editor
{
    [CustomEditor(typeof(TlBondCommand))]
    public sealed class TlBondCommandEditor : UnityEditor.Editor
    {
        public override bool RequiresConstantRepaint() => true;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var actor = (TlBondCommand)target;
            if (!actor.Config)
            {
                EditorGUILayout.HelpBox("Assign a Bond Playground Config to run arena commands.", MessageType.Warning);
                return;
            }

            if (actor.BindingIssue != null)
                EditorGUILayout.HelpBox(actor.BindingIssue, MessageType.Warning);
            if (actor.LastResult.Reason != Reason.None)
                EditorGUILayout.HelpBox(actor.LastResult.Reason.ToString(), MessageType.Warning);

            DrawUnit("Me", actor.Unit(0));
            if (actor.TargetSlot > 0)
                DrawUnit("Target", actor.Unit(actor.TargetSlot));
            EditorGUILayout.IntField("Arena speed (bp)", actor.TimeScaleBp);
        }

        static void DrawUnit(string label, BondUnitState unit)
        {
            if (unit.MaxHealth <= 0)
            {
                EditorGUILayout.HelpBox("Choose a target slot inside this arena.", MessageType.Warning);
                return;
            }
            var rect = EditorGUILayout.GetControlRect();
            EditorGUI.ProgressBar(rect, (float)unit.Health / unit.MaxHealth,
                $"{label}   HP {unit.Health} / {unit.MaxHealth}");
            EditorGUILayout.LabelField($"Shield {unit.Shield}    Thorns {unit.Thorns}    Speed {unit.Speed}");
        }
    }
}
