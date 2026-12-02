using UnityEngine;

namespace Bond.Influence.Playground
{
    [DisallowMultipleComponent]
    public sealed class BondFollowerAuthoring : MonoBehaviour
    {
        [Tooltip("Speed and wander come from this asset, so every follower changes together.")]
        public BondCrowdSettings Crowd;
    }
}
