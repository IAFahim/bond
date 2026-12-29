using System.Collections.Generic;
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
            else
            {
                var sensorErrors = new List<string>();
                GiSensorResolve.Sensor(sensor, out _, sensorErrors);
                foreach (var error in sensorErrors)
                    problems.Add(("Follower prefab's Gi Sensor: " + error + " Select the prefab to see it and its Fix bindings button.", MessageType.Error));
            }

            if (crowd.Count == 0) problems.Add(("Count is 0: the spawner places no followers.", MessageType.Info));
            if (crowd.Speed == 0f) problems.Add(("Speed is 0: followers stand still.", MessageType.Info));
            return problems;
        }
    }
}
