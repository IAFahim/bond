using Gi.Entities;
using Tl.Pack.Influence;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Bond.Influence
{
    public struct BondMarksSentToGi : IComponentData
    {
        public int MarksLeft;
        public int MarkGainSum;
        public int MarkTicksSum;
    }

    public static class BondInfluenceRules
    {
        public const int GiGainLimit = 16;

        public static sbyte GiGainFromTimeline(int timelineGain)
        {
            return (sbyte)math.clamp(timelineGain, -GiGainLimit, GiGainLimit);
        }

        public static bool TryMarkToSend(in Emission emission, ref BondMarksSentToGi sent, out sbyte gain, out ushort ticks)
        {
            gain = 0;
            ticks = 0;
            var newMarks = emission.MarksLeft - sent.MarksLeft;
            var newGain = emission.MarkGainSum - sent.MarkGainSum;
            var newTicks = emission.MarkTicksSum - sent.MarkTicksSum;
            sent = new BondMarksSentToGi { MarksLeft = emission.MarksLeft, MarkGainSum = emission.MarkGainSum, MarkTicksSum = emission.MarkTicksSum };
            if (newMarks <= 0 || newGain == 0 || newTicks <= 0) return false;

            gain = GiGainFromTimeline(newGain);
            ticks = (ushort)math.clamp(newTicks / newMarks, 1, ushort.MaxValue);
            return true;
        }
    }

    [BurstCompile]
    public struct BondCopyAuraGainIntoGiEmitter : IJobChunk
    {
        [ReadOnly] public ComponentTypeHandle<Emission> Emissions;
        public ComponentTypeHandle<GiEmitter> Emitters;
        public uint LastSystemVersion;

        public unsafe void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            if (!chunk.DidChange(ref Emissions, LastSystemVersion)) return;

            var emissions = (Emission*)chunk.GetComponentDataPtrRO(ref Emissions);
            var current = (GiEmitter*)chunk.GetComponentDataPtrRO(ref Emitters);
            var count = chunk.Count;
            var first = 0;
            while (first < count && current[first].Gain == BondInfluenceRules.GiGainFromTimeline(emissions[first].AuraGain)) first++;
            if (first == count) return;

            var emitters = (GiEmitter*)chunk.GetComponentDataPtrRW(ref Emitters);
            for (var i = first; i < count; i++) emitters[i].Gain = BondInfluenceRules.GiGainFromTimeline(emissions[i].AuraGain);
        }
    }

    [WorldSystemFilter(GiWorlds.SimulationEditor)]
    [UpdateInGroup(typeof(GiSystemGroup))]
    [UpdateAfter(typeof(GiBootstrapSystem))]
    [UpdateBefore(typeof(GiReconcileSystem))]
    [BurstCompile]
    public partial struct BondInfluenceToGiSystem : ISystem
    {
        private EntityQuery _auras;
        private EntityQuery _marksNotTracked;
        private EntityQuery _pulseQueue;
        private ComponentTypeHandle<Emission> _emissions;
        private ComponentTypeHandle<GiEmitter> _emitters;

        public void OnCreate(ref SystemState state)
        {
            _auras = new EntityQueryBuilder(Allocator.Temp).WithAll<Emission>().WithAllRW<GiEmitter>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(ref state);
            _marksNotTracked = new EntityQueryBuilder(Allocator.Temp).WithAll<Emission, GiEmitter, LocalToWorld>().WithNone<BondMarksSentToGi>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(ref state);
            _pulseQueue = new EntityQueryBuilder(Allocator.Temp).WithAllRW<GiPulseSingleton>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
            _emissions = state.GetComponentTypeHandle<Emission>(true);
            _emitters = state.GetComponentTypeHandle<GiEmitter>();
            state.RequireForUpdate<Emission>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!_marksNotTracked.IsEmptyIgnoreFilter) state.EntityManager.AddComponent<BondMarksSentToGi>(_marksNotTracked);

            SendNewMarksToGi(ref state);

            _emissions.Update(ref state);
            _emitters.Update(ref state);
            state.Dependency = new BondCopyAuraGainIntoGiEmitter
            {
                Emissions = _emissions,
                Emitters = _emitters,
                LastSystemVersion = state.LastSystemVersion,
            }.ScheduleParallel(_auras, state.Dependency);
        }

        private void SendNewMarksToGi(ref SystemState state)
        {
            if (_pulseQueue.IsEmptyIgnoreFilter) return;

            var writerTaken = false;
            var pulses = default(NativeQueue<GiPulse>.ParallelWriter);
            foreach (var (emission, emitter, place, sent) in SystemAPI.Query<RefRO<Emission>, RefRO<GiEmitter>, RefRO<LocalToWorld>, RefRW<BondMarksSentToGi>>()
                         .WithChangeFilter<Emission>().WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
            {
                if (!BondInfluenceRules.TryMarkToSend(emission.ValueRO, ref sent.ValueRW, out var gain, out var ticks)) continue;

                if (!writerTaken)
                {
                    pulses = _pulseQueue.GetSingletonRW<GiPulseSingleton>().ValueRW.CreateWriter();
                    writerTaken = true;
                }

                var position = place.ValueRO.Position;
                pulses.Enqueue(new GiPulse
                {
                    Layer = emitter.ValueRO.Layer,
                    Stamp = emitter.ValueRO.Stamp,
                    X = position.x,
                    Y = position.z,
                    Heading = 0f,
                    Scale = 1f,
                    Gain = gain,
                    Ticks = ticks,
                    FadeOut = true,
                });
            }
        }
    }
}
