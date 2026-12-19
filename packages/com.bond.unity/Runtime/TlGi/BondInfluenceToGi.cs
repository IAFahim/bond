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

    public struct BondEmitterOwnGain : IComponentData
    {
        public sbyte Gain;
        public bool Clamped;
    }

    public static class BondInfluenceRules
    {
        public const int GiGainLimit = 16;

        public static sbyte GiGainFromTimeline(int timelineGain)
        {
            return (sbyte)math.clamp(timelineGain, -GiGainLimit, GiGainLimit);
        }

        public static sbyte GiGainWithTimeline(sbyte emitterOwnGain, int timelineGain)
        {
            return GiGainFromTimeline(emitterOwnGain + timelineGain);
        }

        public static bool PastGisLimit(sbyte emitterOwnGain, int timelineGain)
        {
            var asked = emitterOwnGain + timelineGain;
            return asked > GiGainLimit || asked < -GiGainLimit;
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
        public ComponentTypeHandle<BondEmitterOwnGain> OwnGains;
        public ComponentTypeHandle<GiEmitter> Emitters;
        public uint LastSystemVersion;

        public unsafe void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            if (!chunk.DidChange(ref Emissions, LastSystemVersion)) return;

            var emissions = (Emission*)chunk.GetComponentDataPtrRO(ref Emissions);
            var own = (BondEmitterOwnGain*)chunk.GetComponentDataPtrRO(ref OwnGains);
            var current = (GiEmitter*)chunk.GetComponentDataPtrRO(ref Emitters);
            var count = chunk.Count;
            var first = 0;
            while (first < count && current[first].Gain == BondInfluenceRules.GiGainWithTimeline(own[first].Gain, emissions[first].AuraGain)) first++;
            if (first == count) return;

            var emitters = (GiEmitter*)chunk.GetComponentDataPtrRW(ref Emitters);
            for (var i = first; i < count; i++)
            {
                emitters[i].Gain = BondInfluenceRules.GiGainWithTimeline(own[i].Gain, emissions[i].AuraGain);
                if (own[i].Clamped || !BondInfluenceRules.PastGisLimit(own[i].Gain, emissions[i].AuraGain)) continue;
                var clamped = (BondEmitterOwnGain*)chunk.GetComponentDataPtrRW(ref OwnGains);
                clamped[i].Clamped = true;
            }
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
        private EntityQuery _ownGainsNotKept;
        private EntityQuery _marksNotTracked;
        private EntityQuery _pulseQueue;
        private ComponentTypeHandle<Emission> _emissions;
        private ComponentTypeHandle<BondEmitterOwnGain> _ownGains;
        private ComponentTypeHandle<GiEmitter> _emitters;

        public void OnCreate(ref SystemState state)
        {
            _auras = new EntityQueryBuilder(Allocator.Temp).WithAll<Emission>().WithAllRW<BondEmitterOwnGain, GiEmitter>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(ref state);
            _ownGainsNotKept = new EntityQueryBuilder(Allocator.Temp).WithAll<Emission, GiEmitter>().WithNone<BondEmitterOwnGain>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(ref state);
            _marksNotTracked = new EntityQueryBuilder(Allocator.Temp).WithAll<Emission, GiEmitter, LocalToWorld>().WithNone<BondMarksSentToGi>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(ref state);
            _pulseQueue = new EntityQueryBuilder(Allocator.Temp).WithAllRW<GiPulseSingleton>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
            _emissions = state.GetComponentTypeHandle<Emission>(true);
            _ownGains = state.GetComponentTypeHandle<BondEmitterOwnGain>();
            _emitters = state.GetComponentTypeHandle<GiEmitter>();
            state.RequireForUpdate<Emission>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!_marksNotTracked.IsEmptyIgnoreFilter) state.EntityManager.AddComponent<BondMarksSentToGi>(_marksNotTracked);
            if (!_ownGainsNotKept.IsEmptyIgnoreFilter) KeepTheEmittersOwnGain(ref state);

            SendNewMarksToGi(ref state);

            _emissions.Update(ref state);
            _ownGains.Update(ref state);
            _emitters.Update(ref state);
            state.Dependency = new BondCopyAuraGainIntoGiEmitter
            {
                Emissions = _emissions,
                OwnGains = _ownGains,
                Emitters = _emitters,
                LastSystemVersion = state.LastSystemVersion,
            }.ScheduleParallel(_auras, state.Dependency);
        }

        private void KeepTheEmittersOwnGain(ref SystemState state)
        {
            var entities = _ownGainsNotKept.ToEntityArray(Allocator.Temp);
            var emitters = _ownGainsNotKept.ToComponentDataArray<GiEmitter>(Allocator.Temp);
            state.EntityManager.AddComponent<BondEmitterOwnGain>(_ownGainsNotKept);
            for (var i = 0; i < entities.Length; i++)
                state.EntityManager.SetComponentData(entities[i], new BondEmitterOwnGain { Gain = emitters[i].Gain });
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

    // Play worlds only: the editor world also holds the objects of open
    // scenes and tests, and a warning there would be about nothing a player sees.
    [WorldSystemFilter(WorldSystemFilterFlags.Default)]
    [UpdateInGroup(typeof(GiSystemGroup))]
    [UpdateAfter(typeof(BondInfluenceToGiSystem))]
    public partial struct BondInfluenceWarningSystem : ISystem
    {
        private EntityQuery _clipsWithoutEmitter;
        private EntityQuery _ownGains;
        private NativeHashSet<Entity> _toldClamped;
        private int _toldWithoutEmitter;

        public void OnCreate(ref SystemState state)
        {
            _clipsWithoutEmitter = new EntityQueryBuilder(Allocator.Temp).WithAll<Emission>().WithNone<GiEmitter>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(ref state);
            _ownGains = new EntityQueryBuilder(Allocator.Temp).WithAll<BondEmitterOwnGain>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(ref state);
            _ownGains.SetChangedVersionFilter(ComponentType.ReadOnly<BondEmitterOwnGain>());
            _toldClamped = new NativeHashSet<Entity>(4, Allocator.Persistent);
            state.RequireForUpdate<Emission>();
        }

        public void OnDestroy(ref SystemState state)
        {
            if (_toldClamped.IsCreated) _toldClamped.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            TellAboutClipsWithoutAnEmitter(ref state);
            TellAboutGainsPastGisLimit(ref state);
        }

        private void TellAboutClipsWithoutAnEmitter(ref SystemState state)
        {
            var count = _clipsWithoutEmitter.CalculateEntityCountWithoutFiltering();
            if (count <= _toldWithoutEmitter)
            {
                _toldWithoutEmitter = count;
                return;
            }
            _toldWithoutEmitter = count;
            using var entities = _clipsWithoutEmitter.ToEntityArray(Allocator.Temp);
            var names = new System.Text.StringBuilder();
            for (var i = 0; i < entities.Length && i < 3; i++)
                names.Append(i == 0 ? "" : ", ").Append(NameOf(state.EntityManager, entities[i]));
            UnityEngine.Debug.LogWarning("Bond: " + count + " object(s) play Influence clips but have no Gi Emitter Authoring, so their aura and marks reach no Gi field: " + names +
                                         ". Add a Gi Emitter Authoring (Profile, a Persistent layer, a Stamp) to each.");
        }

        private static string NameOf(EntityManager entities, Entity entity)
        {
            var name = entities.GetName(entity);
            return string.IsNullOrEmpty(name) ? entity.ToString() : "'" + name + "'";
        }

        private void TellAboutGainsPastGisLimit(ref SystemState state)
        {
            if (_ownGains.IsEmpty) return;
            using var entities = _ownGains.ToEntityArray(Allocator.Temp);
            using var gains = _ownGains.ToComponentDataArray<BondEmitterOwnGain>(Allocator.Temp);
            for (var i = 0; i < entities.Length; i++)
            {
                if (!gains[i].Clamped || !_toldClamped.Add(entities[i])) continue;
                UnityEngine.Debug.LogWarning("Bond: the Aura clip on " + NameOf(state.EntityManager, entities[i]) + " plus its Gi Emitter's own Gain (" + gains[i].Gain +
                                             ") asks for more than Gi's limit of " + BondInfluenceRules.GiGainLimit + ", so Gi writes " + BondInfluenceRules.GiGainLimit +
                                             ". Raise the stamp's Value for a stronger pull.");
            }
        }
    }
}
