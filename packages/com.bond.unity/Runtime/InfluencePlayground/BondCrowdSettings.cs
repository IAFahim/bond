using UnityEngine;

namespace Bond.Influence.Playground
{
    [CreateAssetMenu(menuName = "Bond/Influence Playground/Crowd Settings", fileName = "Crowd")]
    public sealed class BondCrowdSettings : ScriptableObject
    {
        [Header("Who")]
        [Tooltip("The prefab spawned for each follower. It needs Bond Follower Authoring, Gi Sensor Authoring with Gradient on, and a profile binding that writes that gradient. Gi Splat Authoring keeps followers apart.")]
        public GameObject FollowerPrefab;

        [Header("How many and where")]
        [Tooltip("How many followers the spawner places when the scene starts.")]
        [Min(0)]
        public int Count = 600;

        [Tooltip("Followers start inside this circle around the spawner, in metres.")]
        [Min(0f)]
        public float SpawnRadius = 30f;

        [Tooltip("The same seed puts the same followers on the same spots every run.")]
        public uint Seed = 1;

        [Header("How they move")]
        [Tooltip("Walking speed in metres per second. 0 stops every follower.")]
        [Min(0f)]
        public float Speed = 8f;

        [Tooltip("How much each follower drifts at random. Where the field is flat they only drift; where it slopes they climb it.")]
        [Range(0f, 2f)]
        public float Wander = 0.35f;

        [Tooltip("Each follower's speed differs by up to this fraction, so the crowd does not move in lockstep.")]
        [Range(0f, 1f)]
        public float SpeedSpread = 0.3f;
    }
}
