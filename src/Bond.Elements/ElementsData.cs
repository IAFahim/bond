using System.Collections.Generic;
using Py;

namespace Bond.Elements
{
    public sealed class ElementsMaterial
    {
        public string Name;
        public int Burns;
        public int IgniteAt;
        public int Fuel;
        public int FlameHeat;
        public int HeatRate;
        public int Conducts;
        public bool ConductsWhenWet;
        public int Freezes;
        public int FreezeAt;
        public int ThawAt;
        public int ColdAura;
        public int WetAura;
        public int Wet;
        public int Heat;
        public int Health;
    }

    public struct ElementsStamp
    {
        public int Radius;
        public int Value;
        public int Per;
    }

    public sealed class ElementsVerb
    {
        public string Name;
        public string Channel;
        public int MaxAmount;
    }

    public sealed class ElementsTuning
    {
        public float GiUnitsPerMeter;
        public ElementsStamp HeatStamp;
        public ElementsStamp ColdStamp;
        public ElementsStamp WetStamp;
        public ElementsStamp ShockStamp;
        public int ChargePerShockGain;
        public float ConductReach;
        public float DownwindSeconds;
        public float UpdraftSpeed;
        public float UpdraftHeight;
        public float UpdraftHalfWidth;
        public float UpdraftDrag;
        public float FrozenFriction;
        public float CharredFriction;
        public int HistoryFrames;
        public ElementsHeatSpread HeatSpread;
        public List<ElementsVerb> Verbs = new List<ElementsVerb>();
    }

    public sealed class ElementsHeatSpread
    {
        public int Neighbours;
        public float Share;
        public float Decay;
        public float WindPerMps;
        public int WetBlocks;
    }

    public enum ElementsBody : byte
    {
        Static,
        Dynamic
    }

    public sealed class ElementsThing
    {
        public string Name;
        public string Group;
        public string Material;
        public V3 Position;
        public V3 HalfSize;
        public ElementsBody Body;
        public bool Solid;
        public float Mass;
    }

    public struct ElementsCommand
    {
        public int Frame;
        public string Verb;
        public string Target;
        public int Amount;
    }

    public sealed class ElementsScene
    {
        public int GridPower;
        public float GridX;
        public float GridZ;
        public float GridSize;
        public float GroundHalfSize;
        public V3 Gravity;
        public List<ElementsThing> Things = new List<ElementsThing>();
        public List<WindVolume> Wind = new List<WindVolume>();
        public List<WaterVolume> Water = new List<WaterVolume>();
        public List<ElementsCommand> Script = new List<ElementsCommand>();
    }
}
