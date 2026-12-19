using System;
using System.Collections.Generic;
using Unity.Entities;

namespace Bond.Unity.Sv
{
    public struct BondUnit : IComponentData
    {
        public int Index;
    }

    public interface IBondSceneClips : IBondHostBridge
    {
        IReadOnlyList<string> ClipNames { get; }

        bool TryGetEntity(int unit, out Entity entity);
    }

    public interface IBondSceneMotions : IBondHostBridge
    {
        int MostClips { get; }

        IReadOnlyList<string> Characters { get; }
    }

    public static class BondSceneClips
    {
        public const int FirstId = 256;

        public const int MaxClips = BondPorts.SaClipEdgeFirst - FirstId;

        public static int IndexOf(uint clip, int count) => clip >= FirstId && clip - FirstId < (uint)count ? (int)(clip - FirstId) : -1;
    }
}
