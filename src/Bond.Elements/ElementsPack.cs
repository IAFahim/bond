using System.Collections.Generic;
using Sv.Columns;

namespace Bond.Elements
{
    public static class ElementsPack
    {
        public static ColumnPack Compose(string lawJson, IReadOnlyList<ElementsMaterial> materials)
        {
            ColumnPack pack = PackJson.Read(lawJson);
            for (int i = 0; i < materials.Count; i++)
                pack.Templates.Add(TemplateOf(materials[i]));
            return pack;
        }

        public static TemplateSpec TemplateOf(ElementsMaterial material)
        {
            var template = new TemplateSpec(material.Name);
            template.Values["Burns"] = material.Burns;
            template.Values["IgniteAt"] = material.IgniteAt;
            template.Values["Fuel"] = material.Fuel;
            template.Values["FlameHeat"] = material.FlameHeat;
            template.Values["Conducts"] = material.Conducts;
            template.Values["Freezes"] = material.Freezes;
            template.Values["FreezeAt"] = material.FreezeAt;
            template.Values["ThawAt"] = material.ThawAt;
            template.Values["ColdAura"] = material.ColdAura;
            template.Values["WetAura"] = material.WetAura;
            template.Values["Wet"] = material.Wet;
            template.Values["Heat"] = material.Heat;
            template.Values["Health"] = material.Health;
            template.Ops.Add(new OpSpec("Warming", material.HeatRate, "HeatSensed"));
            template.Ops.Add(new OpSpec("Warming", -material.HeatRate, "ColdSensed"));
            return template;
        }
    }

    public readonly struct ElementsLanes
    {
        public readonly int Heat;
        public readonly int HeatSensed;
        public readonly int ColdSensed;
        public readonly int WetSensed;
        public readonly int ShockSensed;
        public readonly int InWater;
        public readonly int Wet;
        public readonly int Burning;
        public readonly int Fuel;
        public readonly int Health;
        public readonly int Charge;
        public readonly int Struck;
        public readonly int FlameHeat;
        public readonly int ColdAura;
        public readonly int WetAura;
        public readonly int Ignite;
        public readonly int OnFire;
        public readonly int Extinguished;
        public readonly int BurnedOut;
        public readonly int Frozen;
        public readonly int Thawed;
        public readonly int Charged;
        public readonly int Ash;

        public ElementsLanes(CompiledPack pack)
        {
            Heat = pack.Lane("Heat");
            HeatSensed = pack.Lane("HeatSensed");
            ColdSensed = pack.Lane("ColdSensed");
            WetSensed = pack.Lane("WetSensed");
            ShockSensed = pack.Lane("ShockSensed");
            InWater = pack.Lane("InWater");
            Wet = pack.Lane("Wet");
            Burning = pack.Lane("Burning");
            Fuel = pack.Lane("Fuel");
            Health = pack.Lane("Health");
            Charge = pack.Lane("Charge");
            Struck = pack.Lane("Struck");
            FlameHeat = pack.Lane("FlameHeat");
            ColdAura = pack.Lane("ColdAura");
            WetAura = pack.Lane("WetAura");
            Ignite = pack.Event("Ignite");
            OnFire = pack.Event("OnFire");
            Extinguished = pack.Event("Extinguished");
            BurnedOut = pack.Event("BurnedOut");
            Frozen = pack.Event("Frozen");
            Thawed = pack.Event("Thawed");
            Charged = pack.Event("Charged");
            Ash = pack.Event("Ash");
        }
    }
}
