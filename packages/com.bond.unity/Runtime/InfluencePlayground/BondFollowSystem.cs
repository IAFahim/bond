using Gi.Entities;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Bond.Influence.Playground
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(GiSystemGroup))]
    [BurstCompile]
    public partial struct BondFollowSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BondFollower>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.Dependency = new WalkUpTheSensedGradient { SecondsThisStep = SystemAPI.Time.DeltaTime }.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct WalkUpTheSensedGradient : IJobEntity
    {
        public float SecondsThisStep;

        private void Execute(ref LocalTransform place, ref BondFollower follower, in GiSensorGradient sensed)
        {
            var random = new Random(follower.Rng);
            var drift = random.NextFloat2Direction() * follower.Wander;
            follower.Rng = random.state;
            var heading = sensed.Gradient + drift;
            var headingLength = math.length(heading);
            if (headingLength < 1e-4f) return;
            var stepThisTick = heading / headingLength * follower.MetresPerSecond * SecondsThisStep;
            place.Position += new float3(stepThisTick.x, 0f, stepThisTick.y);
        }
    }
}
