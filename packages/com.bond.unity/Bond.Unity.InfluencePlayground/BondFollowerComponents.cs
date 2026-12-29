using Unity.Entities;

namespace Bond.Influence.Playground
{
    public struct BondFollower : IComponentData
    {
        public float MetresPerSecond;
        public float Wander;
        public uint Rng;
    }

    public struct BondCrowdSpawner : IComponentData
    {
        public Entity FollowerPrefab;
        public int Count;
        public float SpawnRadius;
        public uint Seed;
        public float SpeedSpread;
    }
}
