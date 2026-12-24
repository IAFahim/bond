using System;
using System.Collections.Generic;
using Bond.Elements;
using UnityEngine;

namespace Bond.Unity.Elements
{
    [CreateAssetMenu(menuName = "Bond/Elements/Materials", fileName = "ElementsMaterials")]
    public sealed class BondElementsMaterials : ScriptableObject
    {
        [Serializable]
        public sealed class Row
        {
            [Tooltip("The name a thing uses to pick this material.")]
            public string Name;
            [Tooltip("Tint of a thing made of this material when nothing is happening to it.")]
            public Color Look = Color.gray;
            [Tooltip("1 if it can burn.")]
            [Range(0, 1)] public int Burns;
            [Tooltip("Heat at which a dry thing catches fire.")]
            public int IgniteAt;
            [Tooltip("Frames it burns before it burns out.")]
            [Min(0)] public int Fuel;
            [Tooltip("Heat it adds to itself each frame while burning, and how strongly its flame heats others (Gi gain 0 to 16).")]
            [Range(0, 16)] public int FlameHeat;
            [Tooltip("Heat it takes in per sensed point of heat or cold each frame.")]
            [Range(0, 16)] public int HeatRate;
            [Tooltip("1 for metal: a strike on connected metal reaches all of it.")]
            [Range(0, 1)] public int Conducts;
            [Tooltip("Relay charge only while wet, as water does. Conducts overrides this setting.")]
            public bool ConductsWhenWet;
            [Tooltip("1 if it freezes when it is wet and cold enough.")]
            [Range(0, 1)] public int Freezes;
            [Tooltip("Heat at or below which a wet thing freezes.")]
            public int FreezeAt;
            [Tooltip("Heat at or above which a frozen thing thaws.")]
            public int ThawAt;
            [Tooltip("Cold it gives off while frozen (Gi gain 0 to 16).")]
            [Range(0, 16)] public int ColdAura;
            [Tooltip("Wetness it gives off all the time (Gi gain 0 to 16).")]
            [Range(0, 16)] public int WetAura;
            [Tooltip("Wetness at the start, 0 to 1000.")]
            [Range(0, 1000)] public int Wet;
            [Tooltip("Heat at the start.")]
            public int Heat;
            [Tooltip("Health at the start; burning takes 1 a frame.")]
            [Min(0)] public int Health;
        }

        [Tooltip("One row per material. Things name a row by Name.")]
        public List<Row> Rows = new List<Row>();

        public List<ElementsMaterial> ToMaterials()
        {
            var list = new List<ElementsMaterial>(Rows.Count);
            foreach (Row r in Rows)
                list.Add(new ElementsMaterial
                {
                    Name = r.Name, Burns = r.Burns, IgniteAt = r.IgniteAt, Fuel = r.Fuel, FlameHeat = r.FlameHeat, HeatRate = r.HeatRate,
                    Conducts = r.Conducts, ConductsWhenWet = r.ConductsWhenWet, Freezes = r.Freezes, FreezeAt = r.FreezeAt, ThawAt = r.ThawAt, ColdAura = r.ColdAura,
                    WetAura = r.WetAura, Wet = r.Wet, Heat = r.Heat, Health = r.Health,
                });
            return list;
        }

        public void Fill(IReadOnlyList<ElementsMaterial> materials, IReadOnlyDictionary<string, Color> looks)
        {
            Rows.Clear();
            foreach (ElementsMaterial m in materials)
                Rows.Add(new Row
                {
                    Name = m.Name, Look = looks != null && looks.TryGetValue(m.Name, out Color c) ? c : Color.gray,
                    Burns = m.Burns, IgniteAt = m.IgniteAt, Fuel = m.Fuel, FlameHeat = m.FlameHeat, HeatRate = m.HeatRate,
                    Conducts = m.Conducts, ConductsWhenWet = m.ConductsWhenWet, Freezes = m.Freezes, FreezeAt = m.FreezeAt, ThawAt = m.ThawAt, ColdAura = m.ColdAura,
                    WetAura = m.WetAura, Wet = m.Wet, Heat = m.Heat, Health = m.Health,
                });
        }

        public Color LookOf(string material)
        {
            foreach (Row r in Rows) if (r.Name == material) return r.Look;
            return Color.gray;
        }
    }
}
