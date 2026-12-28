using UnityEngine;

namespace Bond.Unity.Elements
{
    [CreateAssetMenu(menuName = "Bond/Elements/Presentation", fileName = "ElementsPresentation")]
    public sealed class BondElementsPresentation : ScriptableObject
    {
        [Header("Body tints")]
        public Color Flame;
        public Color Ice;
        public Color Spark;
        public Color Ash;
        [Tooltip("Fraction of a wet body's original brightness.")]
        [Range(0f, 1f)] public float WetShade;
        [Range(0f, 1f)] public float IceMix;
        [Range(0f, 1f)] public float FlameLow;
        [Range(0f, 1f)] public float FlameHigh;
        [Tooltip("Simulation frames between bright and dim phases.")]
        [Min(1)] public int FlickerFrames;

        [Header("Gi overlay")]
        public Color Hot;
        public Color Cold;
        [Tooltip("Gi field value that gives the overlay full intensity.")]
        [Min(1f)] public float OverlayFull;
        [Tooltip("Height of the overlay in metres above the ground.")]
        public float OverlayHeight;
    }
}
