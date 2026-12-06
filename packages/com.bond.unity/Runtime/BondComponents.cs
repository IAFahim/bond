using Unity.Entities;

namespace Bond.Unity
{
    public unsafe struct BondWorldState : IComponentData
    {
        public BondArenaRuntime* Runtime;
        public int AutoStep;
        public int LastProbeResult;
        public uint LastFrame;
        public ulong LastStateHash;
        public ulong LastStepNs;
        public byte OwnedBySystem;
    }

    public struct BondUnitLink : IComponentData
    {
        public uint Slot;
    }

    public struct BondStepRequest : IComponentData
    {
        public int PendingRewind;
        public uint RewindTargetFrame;
    }

    public struct BondPresetRow : IBufferElementData
    {
        public long PresetKey;
        public PresetActionKind Kind;
        public Who TargetWho;
        public ushort Verb;
        public int Amount;
        public int Frames;
        public int ReactorId;
        public int SecondaryReactorId;
        public int RewindDeltaFrames;
    }
}
