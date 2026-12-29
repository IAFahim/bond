using Gi.Entities;
using Gi.Entities.Authoring;
using Unity.Entities;
using UnityEngine;

namespace Bond.Unity.Sv.Gi
{
    public struct BondGiAura : IComponentData
    {
        public GiLayerKey Layer;
        public GiStampKey Stamp;
        public sbyte Gain;
        public short AreaThreshold;
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Bond/Bond Gi Aura")]
    public sealed class BondGiAuraAuthoring : MonoBehaviour
    {
        [Tooltip("The Gi profile of this SubScene: the one on its Gi Profile Authoring. place_aura writes into that field, so the Field Window, sensors and the crowd see it.")]
        public GiProfile Profile;
        [Tooltip("The layer auras write. It must be a Persistent layer in the profile's stack.")]
        public GiLayerAsset Layer;
        [Tooltip("The shape of an aura. It must be on the profile's Stamps list.")]
        public GiStampAsset Stamp;
        [Tooltip("How strongly an aura writes when the command or rule gives no amount, -16 to 16. A cell gets Gain times the stamp's Value.")]
        [Range(-16, 16)] public int Gain = 4;
        [Tooltip("A unit is in the area (rules: area 0 enter and leave) while the field under it is at least this value.")]
        [Min(1)] public int AreaThreshold = 1;
    }
}
