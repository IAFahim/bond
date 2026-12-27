using UnityEngine;

namespace Bond.Unity.SvLego
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Bond/Bond Unit")]
    public sealed class BondUnitAuthoring : MonoBehaviour
    {
        [Tooltip("The same world settings the playground uses. Its cast is the list of units to pick from.")]
        public BondSvLegoWorldSettings WorldSettings;

        [Tooltip("The unit of the cast this object is. Rules about that unit play this object's timelines, and play_motion plays its SA character. On a py Body it receives scene trigger and touch rules.")]
        [Min(0)] public int Unit;
    }
}
