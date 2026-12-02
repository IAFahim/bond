using Gi.Entities.Authoring;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Bond.Influence.Playground.Editor
{
    public sealed class BondFollowerBaker : Baker<BondFollowerAuthoring>
    {
        public override void Bake(BondFollowerAuthoring authoring)
        {
            DependsOn(authoring.Crowd);
            if (authoring.Crowd == null)
            {
                Debug.LogError("Bond Follower on '" + authoring.name + "' has no Crowd: assign a Bond Crowd Settings asset (Assets/BondInfluencePlayground/Crowd/Crowd). Nothing was baked.", authoring);
                return;
            }

            var sensor = GetComponent<GiSensorAuthoring>();
            if (sensor == null || !sensor.Gradient)
            {
                Debug.LogError("Bond Follower on '" + authoring.name + "' needs Gi Sensor Authoring with Gradient on, on the same object: that is what it walks up. Nothing was baked.", authoring);
                return;
            }

            var entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new BondFollower
            {
                MetresPerSecond = authoring.Crowd.Speed,
                Wander = authoring.Crowd.Wander,
                Rng = math.hash(authoring.transform.position) | 1u,
            });
        }
    }
}
