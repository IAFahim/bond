using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Bond.Influence.Playground
{
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [BurstCompile]
    public partial struct BondCrowdSpawnSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BondCrowdSpawner>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var entities = state.EntityManager;
            var spawners = SystemAPI.QueryBuilder().WithAll<BondCrowdSpawner, LocalToWorld>().Build().ToEntityArray(Allocator.Temp);
            foreach (var spawnerEntity in spawners)
            {
                var spawner = entities.GetComponentData<BondCrowdSpawner>(spawnerEntity);
                var centre = entities.GetComponentData<LocalToWorld>(spawnerEntity).Position;
                entities.RemoveComponent<BondCrowdSpawner>(spawnerEntity);
                if (spawner.Count <= 0 || spawner.FollowerPrefab == Entity.Null) continue;

                var prefabPlace = entities.GetComponentData<LocalTransform>(spawner.FollowerPrefab);
                var followers = entities.Instantiate(spawner.FollowerPrefab, spawner.Count, Allocator.Temp);
                var random = Random.CreateFromIndex(spawner.Seed);
                foreach (var follower in followers)
                {
                    var angle = random.NextFloat(2f * math.PI);
                    var distanceFromCentre = math.sqrt(random.NextFloat()) * spawner.SpawnRadius;
                    var spot = new float3(centre.x + math.cos(angle) * distanceFromCentre, centre.y + prefabPlace.Position.y, centre.z + math.sin(angle) * distanceFromCentre);
                    entities.SetComponentData(follower, prefabPlace.WithPosition(spot));
                    var walker = entities.GetComponentData<BondFollower>(follower);
                    walker.MetresPerSecond *= 1f + random.NextFloat(-spawner.SpeedSpread, spawner.SpeedSpread);
                    walker.Rng = random.NextUInt(1u, uint.MaxValue);
                    entities.SetComponentData(follower, walker);
                }
            }
        }
    }
}
