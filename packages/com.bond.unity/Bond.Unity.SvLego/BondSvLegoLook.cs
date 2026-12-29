using UnityEngine;

namespace Bond.Unity.SvLego
{
    [CreateAssetMenu(menuName = "Bond/Sv Lego Look", fileName = "BondSvLegoLook")]
    public sealed class BondSvLegoLook : ScriptableObject
    {
        [Header("Where the units stand")]
        [Tooltip("Radius of the ring the units stand on, in metres")]
        [Min(0f)] public float RingRadius = 7f;
        [Tooltip("Width of a unit's body, in metres")]
        [Min(0.1f)] public float BodyWidth = 1.2f;

        [Header("Height shows Power")]
        [Tooltip("The Power a unit has when its body is 1 metre tall")]
        public int PowerAtOneMetre = 10;
        [Tooltip("How much more Power adds one metre of height")]
        [Min(1)] public int PowerPerMetre = 60;
        [Tooltip("Shortest and tallest a living unit gets, in metres")]
        [Min(0.05f)] public float ShortestBody = 0.5f;
        [Min(0.05f)] public float TallestBody = 3f;
        [Tooltip("Height of a dead unit, in metres")]
        [Min(0.05f)] public float DeadBody = 0.4f;

        [Header("Colour shows Health")]
        [Tooltip("A unit at full health")]
        public Color Healthy = new Color(0.2f, 0.9f, 0.45f);
        [Tooltip("A unit at 0 health; in between the colour blends")]
        public Color Hurt = new Color(0.95f, 0.2f, 0.2f);
        public Color Dead = new Color(0.25f, 0.25f, 0.28f);
        [Tooltip("Blended over a stunned unit")]
        public Color Stunned = new Color(1f, 0.9f, 0.1f);
        [Tooltip("How much of the stun colour shows: 0 none, 1 all")]
        [Range(0f, 1f)] public float StunnedBlend = 0.65f;

        [Header("Rings and floor")]
        [Tooltip("The ring under a unit that has Shield above 0")]
        public Color Shield = new Color(0.3f, 0.85f, 1f);
        [Tooltip("Diameter of the shield ring, in metres")]
        [Min(0.1f)] public float ShieldRingSize = 2.2f;
        [Tooltip("The ring under the unit the HUD's commands go to")]
        public Color TargetMarker = Color.white;
        [Tooltip("Diameter of the target ring, in metres")]
        [Min(0.1f)] public float TargetMarkerSize = 2.8f;
        public Color Floor = new Color(0.1f, 0.13f, 0.19f);

        public float BodyHeight(int power, bool dead) =>
            dead ? DeadBody : Mathf.Clamp(1f + (power - PowerAtOneMetre) / (float)PowerPerMetre, ShortestBody, Mathf.Max(ShortestBody, TallestBody));

        public Color BodyColour(float healthRatio, bool stunned, bool dead)
        {
            if (dead) return Dead;
            Color c = Color.Lerp(Hurt, Healthy, Mathf.Clamp01(healthRatio));
            return stunned ? Color.Lerp(c, Stunned, StunnedBlend) : c;
        }
    }
}
