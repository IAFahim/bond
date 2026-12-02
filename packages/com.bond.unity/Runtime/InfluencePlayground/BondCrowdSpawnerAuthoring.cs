using UnityEngine;

namespace Bond.Influence.Playground
{
    [DisallowMultipleComponent]
    public sealed class BondCrowdSpawnerAuthoring : MonoBehaviour
    {
        [Tooltip("What to spawn, how many and how far out. Followers start in a circle around this object.")]
        public BondCrowdSettings Crowd;

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (Crowd == null) return;
            UnityEditor.Handles.color = new Color(0.3f, 0.7f, 1f, 0.9f);
            UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, Crowd.SpawnRadius);
        }
#endif
    }
}
