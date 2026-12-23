using System;
using System.Collections.Generic;
using Bond.Elements;
using UnityEngine;

namespace Bond.Unity.Elements
{
    [CreateAssetMenu(menuName = "Bond/Elements/Tuning", fileName = "ElementsTuning")]
    public sealed class BondElementsTuning : ScriptableObject
    {
        [Serializable]
        public struct Stamp
        {
            [Tooltip("Reach in Gi units (metres times Gi Units Per Meter). Zero disables the stamp.")]
            [Range(0, 128)] public int Radius;
            [Tooltip("Stamp height; keep it large (100) so the falloff stays smooth.")]
            [Range(1, 127)] public int Value;
            [Tooltip("The field is divided by this before it becomes a sensed lane.")]
            [Min(1)] public int Per;
        }

        [Serializable]
        public sealed class Verb
        {
            [Tooltip("The verb's name in scripts.")]
            public string Name;
            [Tooltip("The sv channel the verb sends to.")]
            public string Channel;
            [Tooltip("The largest amount one command may send.")]
            [Min(1)] public int MaxAmount;
        }

        [Tooltip("Gi units per meter; 2 makes a radius of 4 reach 2 m.")]
        [Min(0.25f)] public float GiUnitsPerMeter;
        [Tooltip("How far burning things heat others.")]
        public Stamp HeatStamp;
        [Tooltip("How far frozen ice cools others.")]
        public Stamp ColdStamp;
        [Tooltip("How far water soaks others.")]
        public Stamp WetStamp;
        [Tooltip("How far a live conductor shocks wet things.")]
        public Stamp ShockStamp;
        [Tooltip("Charge per point of Gi shock gain (gain caps at 16).")]
        [Min(1)] public int ChargePerShockGain;
        [Tooltip("Meters between conductors that count as one connected piece.")]
        [Min(0f)] public float ConductReach;
        [Tooltip("Seconds of wind speed a flame's heat leans downwind.")]
        [Min(0f)] public float DownwindSeconds;
        [Tooltip("Upward speed of the updraft above a burning thing, m/s.")]
        [Min(0f)] public float UpdraftSpeed;
        [Tooltip("Height of the updraft volume, m.")]
        [Min(0f)] public float UpdraftHeight;
        [Tooltip("Half width of the updraft volume, m.")]
        [Min(0f)] public float UpdraftHalfWidth;
        [Tooltip("How hard the updraft drags bodies to its speed.")]
        [Min(0f)] public float UpdraftDrag;
        [Tooltip("Friction of a frozen body.")]
        [Range(0f, 1f)] public float FrozenFriction;
        [Tooltip("Friction of a burnt-out body.")]
        [Range(0f, 1f)] public float CharredFriction;
        [Tooltip("Frames you can rewind; bond keeps 96, so more does not help.")]
        [Range(0, 96)] public int HistoryFrames;
        [Tooltip("Verbs a script or a player may say: light, splash, strike.")]
        public List<Verb> Verbs = new List<Verb>();

        static Stamp From(ElementsStamp s) => new Stamp { Radius = s.Radius, Value = s.Value, Per = s.Per };

        static ElementsStamp To(Stamp s) => new ElementsStamp { Radius = s.Radius, Value = s.Value, Per = s.Per };

        public ElementsTuning ToTuning()
        {
            var t = new ElementsTuning
            {
                GiUnitsPerMeter = GiUnitsPerMeter, HeatStamp = To(HeatStamp), ColdStamp = To(ColdStamp), WetStamp = To(WetStamp), ShockStamp = To(ShockStamp),
                ChargePerShockGain = ChargePerShockGain, ConductReach = ConductReach, DownwindSeconds = DownwindSeconds,
                UpdraftSpeed = UpdraftSpeed, UpdraftHeight = UpdraftHeight, UpdraftHalfWidth = UpdraftHalfWidth, UpdraftDrag = UpdraftDrag,
                FrozenFriction = FrozenFriction, CharredFriction = CharredFriction, HistoryFrames = HistoryFrames,
            };
            foreach (Verb v in Verbs) t.Verbs.Add(new ElementsVerb { Name = v.Name, Channel = v.Channel, MaxAmount = v.MaxAmount });
            return t;
        }

        public void Fill(ElementsTuning t)
        {
            GiUnitsPerMeter = t.GiUnitsPerMeter; HeatStamp = From(t.HeatStamp); ColdStamp = From(t.ColdStamp); WetStamp = From(t.WetStamp); ShockStamp = From(t.ShockStamp);
            ChargePerShockGain = t.ChargePerShockGain; ConductReach = t.ConductReach; DownwindSeconds = t.DownwindSeconds;
            UpdraftSpeed = t.UpdraftSpeed; UpdraftHeight = t.UpdraftHeight; UpdraftHalfWidth = t.UpdraftHalfWidth; UpdraftDrag = t.UpdraftDrag;
            FrozenFriction = t.FrozenFriction; CharredFriction = t.CharredFriction; HistoryFrames = t.HistoryFrames;
            Verbs.Clear();
            foreach (ElementsVerb v in t.Verbs) Verbs.Add(new Verb { Name = v.Name, Channel = v.Channel, MaxAmount = v.MaxAmount });
        }
    }
}
