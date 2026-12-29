using System.Collections.Generic;
using UnityEngine;

namespace Bond.Unity.Sv.Py
{
    [CreateAssetMenu(menuName = "Bond/Py Stage Settings", fileName = "BondPyStage")]
    public sealed class BondPyStageSettings : ScriptableObject
    {
        [Header("Where the units stand")]
        [Tooltip("Metres per sv place step. A unit at place (x, y) stands at ((x - Centre Place) * this, 0, (y - Centre Place) * this).")]
        [Min(0.01f)] public float MetresPerPlace = 0.875f;
        [Tooltip("The sv place at the middle of the ground")]
        public int CentrePlace = 32;

        [Header("Unit bodies")]
        [Tooltip("Half the width, height and depth of each unit's box, in metres")]
        public Vector3 UnitHalfSize = new Vector3(0.6f, 1f, 0.6f);
        [Tooltip("Mass of each unit, in kg. launch 5000 (5 N·s) sends a 1 kg unit up at 5 m/s.")]
        [Min(0.01f)] public float UnitMass = 1f;

        [Header("Ground")]
        [Tooltip("Half the width and depth of the ground box, in metres. Its top is at height 0.")]
        public Vector2 GroundHalfSize = new Vector2(20f, 20f);
        [Tooltip("The ground's touch name: its id in the pack's touches (packs/lego words.bond.json). Rules say: When touch Ground starts. -1: the ground has no name.")]
        [Min(-1)] public int GroundTouch = 0;

        [Header("Trigger pad")]
        [Tooltip("Middle of the pad, in metres. Units pass through it and raise trigger edges.")]
        public Vector3 PadCentre = new Vector3(0f, 0.5f, 0f);
        [Tooltip("Half the width, height and depth of the pad, in metres")]
        public Vector3 PadHalfSize = new Vector3(1.5f, 0.5f, 1.5f);
        [Tooltip("The pad's trigger name: its id in the pack's triggers. Rules say: When a unit enters trigger Pad. -1: no pad.")]
        [Min(-1)] public int PadTrigger = 0;

        [Header("Teleport")]
        [Tooltip("Where teleport N sends a unit, in metres: N is the index in this list")]
        public List<Vector3> Anchors = new List<Vector3>
        {
            new Vector3(0f, 1f, 0f),
            new Vector3(0f, 6f, 0f),
            new Vector3(-10f, 1f, 0f),
            new Vector3(10f, 1f, 0f),
        };

        [Header("World")]
        [Tooltip("Gravity, in m/s²")]
        public Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        [Tooltip("How many bodies py makes room for at start (it grows when needed)")]
        [Min(16)] public int BodyCapacity = 256;

        public List<string> Problems()
        {
            var problems = new List<string>();
            if (UnitHalfSize.x <= 0f || UnitHalfSize.y <= 0f || UnitHalfSize.z <= 0f) problems.Add("Unit Half Size needs every side above 0.");
            if (GroundHalfSize.x <= 0f || GroundHalfSize.y <= 0f) problems.Add("Ground Half Size needs both sides above 0.");
            if (PadTrigger >= 0 && (PadHalfSize.x <= 0f || PadHalfSize.y <= 0f || PadHalfSize.z <= 0f)) problems.Add("Pad Half Size needs every side above 0.");
            if (Anchors.Count > ushort.MaxValue) problems.Add("Too many anchors.");
            return problems;
        }
    }
}
