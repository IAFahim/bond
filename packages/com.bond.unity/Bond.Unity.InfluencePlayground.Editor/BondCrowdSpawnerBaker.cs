using Unity.Entities;
using UnityEngine;

namespace Bond.Influence.Playground.Editor
{
    public sealed class BondCrowdSpawnerBaker : Baker<BondCrowdSpawnerAuthoring>
    {
        public override void Bake(BondCrowdSpawnerAuthoring authoring)
        {
            DependsOn(authoring.Crowd);
            if (authoring.Crowd == null)
            {
                Debug.LogError("Bond Crowd Spawner on '" + authoring.name + "' has no Crowd: assign a Bond Crowd Settings asset (Assets/BondInfluencePlayground/Crowd/Crowd). Nothing was baked.", authoring);
                return;
            }

            var prefab = authoring.Crowd.FollowerPrefab;
            DependsOn(prefab);
            if (prefab == null)
            {
                Debug.LogError("The Crowd settings '" + authoring.Crowd.name + "' have no Follower Prefab: assign one (Assets/BondInfluencePlayground/Crowd/Follower). Nothing was baked.", authoring.Crowd);
                return;
            }

            if (GetComponent<BondFollowerAuthoring>(prefab) == null)
            {
                Debug.LogError("The follower prefab '" + prefab.name + "' has no Bond Follower Authoring, so spawned copies would not walk. Add it to the prefab. Nothing was baked.", prefab);
                return;
            }

            var entity = GetEntity(TransformUsageFlags.WorldSpace);
            AddComponent(entity, new BondCrowdSpawner
            {
                FollowerPrefab = GetEntity(prefab, TransformUsageFlags.Dynamic),
                Count = authoring.Crowd.Count,
                SpawnRadius = authoring.Crowd.SpawnRadius,
                Seed = authoring.Crowd.Seed,
                SpeedSpread = authoring.Crowd.SpeedSpread,
            });
        }
    }
}
