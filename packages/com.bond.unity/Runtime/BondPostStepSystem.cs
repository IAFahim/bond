using Unity.Entities;
using Unity.Jobs;

namespace Bond.Unity
{
    [DisableAutoCreation]
    [UpdateInGroup(typeof(BondArenaStepGroup))]
    [UpdateAfter(typeof(BondPreStepSystem))]
    public partial struct BondPostStepSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BondWorldState>();
        }

        public void OnDestroy(ref SystemState state)
        {
        }

        public unsafe void OnUpdate(ref SystemState state)
        {
            ref var worldState = ref SystemAPI.GetSingletonRW<BondWorldState>().ValueRW;
            BondArenaRuntime* rt = worldState.Runtime;
            if (rt == null || rt->Initialized == 0) return;

            if (worldState.AutoStep == 0)
            {
                state.Dependency.Complete();
                worldState.LastFrame = rt->CurrentFrame;
                worldState.LastStateHash = rt->LastStateHash;
                worldState.LastProbeResult = rt->LastApplyProbeResult;
                return;
            }

            var observeJob = new BondObserveStepJob
            {
                Runtime = rt
            };
            JobHandle h = observeJob.Schedule(state.Dependency);
            h.Complete();

            worldState.LastFrame = rt->CurrentFrame;
            worldState.LastStateHash = rt->LastStateHash;
            worldState.LastProbeResult = rt->LastApplyProbeResult;
            state.Dependency = default;
        }
    }
}
