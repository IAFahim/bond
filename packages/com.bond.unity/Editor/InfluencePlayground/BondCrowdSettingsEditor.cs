using System.Collections.Generic;
using Gi.Entities;
using Gi.Entities.Authoring;
using UnityEditor;

namespace Bond.Influence.Playground.Editor
{
    [CustomEditor(typeof(BondCrowdSettings))]
    public sealed class BondCrowdSettingsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            foreach (var (problem, severity) in Problems((BondCrowdSettings)target))
                EditorGUILayout.HelpBox(problem, severity);
        }

        public static List<(string Problem, MessageType Severity)> Problems(BondCrowdSettings crowd)
        {
            var problems = new List<(string, MessageType)>();
            if (crowd.FollowerPrefab == null)
            {
                problems.Add(("Assign a Follower Prefab: nothing spawns without one.", MessageType.Error));
                return problems;
            }

            if (crowd.FollowerPrefab.GetComponent<BondFollowerAuthoring>() == null)
                problems.Add(("The follower prefab has no Bond Follower Authoring, so spawned followers would not walk.", MessageType.Error));

            var sensor = crowd.FollowerPrefab.GetComponent<GiSensorAuthoring>();
            if (sensor == null || !sensor.Gradient)
                problems.Add(("The follower prefab needs Gi Sensor Authoring with Gradient on: that is the slope followers walk up.", MessageType.Error));
            else if (sensor.Profile != null && !WritesSensedGradient(sensor.Profile, sensor.Layer))
                problems.Add(("The profile '" + sensor.Profile.name + "' has no Gradient binding on layer '" + (sensor.Layer == null ? "none" : sensor.Layer.name) +
                              "' that writes Gi Sensor Gradient. Add one in the profile's Bindings, or followers sense a flat field.", MessageType.Error));

            if (crowd.Count == 0) problems.Add(("Count is 0: the spawner places no followers.", MessageType.Info));
            if (crowd.Speed == 0f) problems.Add(("Speed is 0: followers stand still.", MessageType.Info));
            return problems;
        }

        public static bool WritesSensedGradient(GiProfile profile, GiLayerAsset layer)
        {
            foreach (var binding in profile.Bindings)
            {
                if (binding.Layer != layer) continue;
                if (binding.Kind != GiBindingKind.Gradient && binding.Kind != GiBindingKind.ValueGradient) continue;
                if (System.Type.GetType(binding.Gradient.Type ?? string.Empty) == typeof(GiSensorGradient) && binding.Gradient.Field == nameof(GiSensorGradient.Gradient))
                    return true;
            }

            return false;
        }
    }
}
