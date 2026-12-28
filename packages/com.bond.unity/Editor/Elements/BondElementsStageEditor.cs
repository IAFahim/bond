using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Bond.Unity.Elements.Editor
{
    [CustomEditor(typeof(BondElementsStage))]
    public sealed class BondElementsStageEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var stage = (BondElementsStage)target;
            string issue = CheckStage(stage);
            if (issue != null) EditorGUILayout.HelpBox(issue, MessageType.Warning);
        }

        static string CheckStage(BondElementsStage stage)
        {
            if (!stage.Law || !stage.Materials || !stage.World || !stage.Tuning || !stage.Presentation)
                return "Assign Law, Materials, World, Tuning and Presentation before playing.";
            if (stage.Tuning.SpreadHeat && stage.Tuning.SpreadNeighbours != 4 && stage.Tuning.SpreadNeighbours != 8)
                return "Spread Neighbours must be 4 or 8.";
            var materials = new HashSet<string>();
            foreach (var row in stage.Materials.Rows)
            {
                if (string.IsNullOrWhiteSpace(row.Name) || !materials.Add(row.Name))
                    return "Give each material a unique name.";
                if (row.Freezes != 0 && row.ThawAt <= row.FreezeAt)
                    return row.Name + " needs Thaw At above Freeze At.";
                if (row.Burns != 0 && row.Fuel <= 0)
                    return row.Name + " needs fuel to burn.";
            }

            var ids = new HashSet<string>();
            foreach (var thing in stage.Things)
            {
                if (!thing || !thing.Body) return "Assign a thing and its body renderer for every entry.";
                if (string.IsNullOrWhiteSpace(thing.SceneId) || !ids.Add(thing.SceneId))
                    return "Give each thing a unique Scene ID.";
                if (!materials.Contains(thing.Material))
                    return thing.SceneId + " needs a material from Elements Materials.";
            }

            foreach (var command in stage.World.Script)
                if (!ids.Contains(command.Target)) return "No thing has the script target ID " + command.Target;
            return null;
        }

        [DrawGizmo(GizmoType.Selected)]
        static void DrawVolumes(BondElementsStage stage, GizmoType type)
        {
            if (!stage.World) return;
            Color previous = Gizmos.color;
            Gizmos.color = Color.cyan;
            foreach (var water in stage.World.Water)
                Gizmos.DrawWireCube((water.Min + water.Max) * 0.5f, water.Max - water.Min);
            Gizmos.color = Color.white;
            foreach (var wind in stage.World.Wind)
                Gizmos.DrawWireCube((wind.Min + wind.Max) * 0.5f, wind.Max - wind.Min);
            Gizmos.color = previous;
        }
    }
}
