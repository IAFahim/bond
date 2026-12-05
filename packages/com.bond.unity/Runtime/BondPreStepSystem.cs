using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;

namespace Bond.Unity
{
    [DisableAutoCreation]
    public partial class BondArenaStepGroup : ComponentSystemGroup
    {
    }

    [DisableAutoCreation]
    [UpdateInGroup(typeof(BondArenaStepGroup), OrderFirst = true)]
    public partial struct BondPreStepSystem : ISystem
    {
        private NativeArray<int> _probeBuffer;
        private byte _probeAllocated;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BondWorldState>();
            _probeBuffer = new NativeArray<int>(1, Allocator.Persistent);
            _probeAllocated = 1;
        }

        public unsafe void OnDestroy(ref SystemState state)
        {
            if (_probeAllocated != 0 && _probeBuffer.IsCreated)
            {
                _probeBuffer.Dispose();
                _probeAllocated = 0;
            }

            if (SystemAPI.HasSingleton<BondWorldState>())
            {
                var ws = SystemAPI.GetSingleton<BondWorldState>();
                if (ws.OwnedBySystem != 0 && ws.Runtime != null)
                {
                    BondArenaRuntime.Destroy(ws.Runtime);
                }
            }
        }

        public unsafe void OnUpdate(ref SystemState state)
        {
            ref var worldState = ref SystemAPI.GetSingletonRW<BondWorldState>().ValueRW;
            BondArenaRuntime* rt = worldState.Runtime;
            if (rt == null || rt->Initialized == 0) return;

            if (_probeAllocated == 0 || !_probeBuffer.IsCreated)
            {
                _probeBuffer = new NativeArray<int>(1, Allocator.Persistent);
                _probeAllocated = 1;
            }

            JobHandle dep = state.Dependency;
            if (SystemAPI.HasSingleton<BondStepRequest>())
            {
                ref var req = ref SystemAPI.GetSingletonRW<BondStepRequest>().ValueRW;
                if (req.PendingRewind != 0)
                {
                    int success = 0;
                    var rewindJob = new BondRewindJob
                    {
                        Runtime = rt,
                        TargetFrame = req.RewindTargetFrame,
                        Success = &success
                    };
                    dep = rewindJob.Schedule(dep);
                    dep.Complete();
                    req.PendingRewind = 0;
                    worldState.LastFrame = rt->CurrentFrame;
                    worldState.LastStateHash = rt->LastStateHash;
                }
            }

            if (worldState.AutoStep == 0)
            {
                _probeBuffer[0] = BondBurstProbe.Unseen;
                var probeOnly = new BondBurstProbeJob { Probe = _probeBuffer };
                dep = probeOnly.Schedule(dep);
                dep.Complete();
                rt->LastApplyProbeResult = _probeBuffer[0];
                worldState.LastProbeResult = _probeBuffer[0];
                state.Dependency = default;
                return;
            }

            rt->LastApplyProbeResult = BondBurstProbe.Unseen;
            var applyJob = new BondApplyStepJob
            {
                Runtime = rt
            };
            dep = applyJob.Schedule(dep);

            var unitsJob = new BondStepUnitsJob
            {
                Runtime = rt
            };
            dep = unitsJob.Schedule(dep);
            state.Dependency = dep;
        }
    }
}
