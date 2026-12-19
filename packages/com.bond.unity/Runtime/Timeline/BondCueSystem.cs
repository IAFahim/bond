using System;
using Tl;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace Bond.Unity.Timeline
{
    public struct BondCueRecord : IBufferElementData
    {
        public uint Frame;
        public ushort Tick;
        public BondCommandClip Cue;
        internal Entity Source;
        internal ushort TrackIndex;

        internal bool Matches(Entity source, in BondCuePulse pulse)
        {
            return Source == source && TrackIndex == pulse.TrackIndex && Tick == pulse.Tick
                && BondCommandClip.Same(in Cue, in pulse.Cue);
        }
    }

    [BurstCompile]
    [UpdateInGroup(typeof(TlSimulationGroup), OrderLast = true)]
    public unsafe partial struct BondCueSystem : ISystem
    {
        private EntityQuery _wsQuery;
        private EntityQuery _inboxQuery;
        private ComponentLookup<BondWorldState> _wsLookup;
        private ComponentLookup<BondCueInbox> _inboxLookup;
        private BufferLookup<BondPresetRow> _presetLookup;
        private NativeList<BondCueRecord> _records;
        private IntPtr _lastRuntime;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _wsQuery = new EntityQueryBuilder(Allocator.Temp).WithAllRW<BondWorldState>().Build(ref state);
            _inboxQuery = new EntityQueryBuilder(Allocator.Temp).WithAllRW<BondCueInbox>().Build(ref state);
            _wsLookup = state.GetComponentLookup<BondWorldState>(false);
            _inboxLookup = state.GetComponentLookup<BondCueInbox>(false);
            _presetLookup = state.GetBufferLookup<BondPresetRow>(true);
            _records = new NativeList<BondCueRecord>(32, Allocator.Persistent);
            _lastRuntime = IntPtr.Zero;
            state.RequireForUpdate(_wsQuery);
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            if (_records.IsCreated)
                _records.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.Dependency.Complete();
            if (_wsQuery.IsEmptyIgnoreFilter || _inboxQuery.IsEmptyIgnoreFilter) return;

            _wsLookup.Update(ref state);
            _inboxLookup.Update(ref state);
            _presetLookup.Update(ref state);

            Entity wsEntity = _wsQuery.GetSingletonEntity();
            if (!_wsLookup.TryGetRefRW(wsEntity, out RefRW<BondWorldState> wsRef)) return;
            ref BondWorldState ws = ref wsRef.ValueRW;
            BondArenaRuntime* rt = ws.Runtime;
            if (rt == null || rt->Initialized == 0) return;

            IntPtr rtPtr = (IntPtr)rt;
            if (rtPtr != _lastRuntime)
            {
                _records.Clear();
                _lastRuntime = rtPtr;
            }

            bool hasPresets = _presetLookup.TryGetBuffer(wsEntity, out DynamicBuffer<BondPresetRow> presets);
            using var entities = _inboxQuery.ToEntityArray(Allocator.Temp);

            for (int e = 0; e < entities.Length; e++)
            {
                Entity source = entities[e];
                if (!_inboxLookup.TryGetRefRW(source, out RefRW<BondCueInbox> inboxRw)) continue;
                ref var inbox = ref inboxRw.ValueRW;
                int count = inbox.Count;
                if (count == 0) continue;

                for (int i = 0; i < count; i++)
                {
                    BondCuePulse p = inbox.At(i);
                    if (p.Direction > 0)
                    {
                        uint admitFrame = rt->Loop.NextFrame;
                        if (HasRecordAtOrAfter(source, in p, admitFrame))
                            continue;

                        BondContext ctx = BondContext.Empty(admitFrame);
                        ctx.Speaker = 0;
                        ctx.Target = 0;
                        ctx.Aimed = rt->UnitCount > 1 ? 1u : 0u;
                        ctx.SetMask = (ushort)rt->SelectionMaskId;

                        AdmitCue(rt, hasPresets ? presets : default, hasPresets, in p.Cue, ref ctx, admitFrame);
                        rt->LastStateHash = BondArenaRuntime.ComputeWorldHash(rt);
                        ws.LastStateHash = rt->LastStateHash;
                        _records.Add(new BondCueRecord
                        {
                            Frame = admitFrame, Tick = p.Tick, Cue = p.Cue, Source = source, TrackIndex = p.TrackIndex,
                        });
                    }
                    else if (p.Direction < 0)
                    {
                        if (TryFindRecordAtOrBefore(source, in p, rt->CurrentFrame, out uint targetFrame))
                        {
                            if (rt->RewindTo(targetFrame))
                            {
                                ws.LastFrame = rt->CurrentFrame;
                                ws.LastStateHash = rt->LastStateHash;
                            }
                        }
                    }
                }

                inbox.Clear();
            }
        }

        private bool HasRecordAtOrAfter(Entity source, in BondCuePulse pulse, uint frame)
        {
            for (int i = _records.Length - 1; i >= 0; i--)
            {
                BondCueRecord r = _records[i];
                if (r.Frame >= frame && r.Matches(source, in pulse))
                    return true;
            }
            return false;
        }

        private bool TryFindRecordAtOrBefore(Entity source, in BondCuePulse pulse, uint currentFrame, out uint frame)
        {
            for (int i = _records.Length - 1; i >= 0; i--)
            {
                BondCueRecord r = _records[i];
                if (r.Frame <= currentFrame && r.Matches(source, in pulse))
                {
                    frame = r.Frame;
                    return true;
                }
            }
            frame = 0;
            return false;
        }

        private static void AdmitCue(
            BondArenaRuntime* rt,
            DynamicBuffer<BondPresetRow> presets,
            bool hasPresets,
            in BondCommandClip cue,
            ref BondContext ctx,
            uint admitFrame)
        {
            if (cue.Action == BondCueAction.Preset)
            {
                if (!hasPresets || !TryFindPreset(presets, in cue, out BondPresetRow row)) return;
                if (row.Kind == PresetActionKind.Rule || row.Kind == PresetActionKind.LoopTrap)
                {
                    if (row.SecondaryReactorId >= 0)
                    {
                        BondCommand sec = default;
                        sec.Verb = BondArenaIds.VerbArmReactor;
                        sec.Who = Who.Me;
                        sec.Presence = Has.Arg0;
                        sec.Arg0 = (uint)row.SecondaryReactorId;
                        rt->Loop.Admit(ref sec, ref ctx, BondArenaIds.IssuerTimeline, 10000, admitFrame);
                    }
                    if (row.ReactorId >= 0)
                    {
                        BondCommand main = default;
                        main.Verb = BondArenaIds.VerbArmReactor;
                        main.Who = Who.Me;
                        main.Presence = Has.Arg0;
                        main.Arg0 = (uint)row.ReactorId;
                        rt->Loop.Admit(ref main, ref ctx, BondArenaIds.IssuerTimeline, 10000, admitFrame);
                    }
                    return;
                }

                if (row.Kind == PresetActionKind.Command || row.Kind == PresetActionKind.SlowMoTimeline)
                {
                    AdmitSimpleCommand(rt, row.Verb, row.TargetWho, row.Amount, row.Frames, ref ctx, admitFrame);
                }
                return;
            }

            if (cue.Action == BondCueAction.Command)
                AdmitSimpleCommand(rt, cue.Verb, cue.Who, cue.Amount, cue.Frames, ref ctx, admitFrame);
        }

        private static bool TryFindPreset(DynamicBuffer<BondPresetRow> presets, in BondCommandClip cue, out BondPresetRow row)
        {
            row = default;
            long key = cue.Choice.PresetKey;
            if (key == 0)
            {
                if (cue.Preset >= presets.Length) return false;
                row = presets[cue.Preset];
                return true;
            }

            bool found = false;
            for (int i = 0; i < presets.Length; i++)
            {
                BondPresetRow candidate = presets[i];
                if (candidate.PresetKey != key) continue;
                if (found) return false;
                row = candidate;
                found = true;
            }
            return found;
        }

        private static void AdmitSimpleCommand(
            BondArenaRuntime* rt,
            ushort verb,
            Who who,
            int amount,
            int frames,
            ref BondContext ctx,
            uint admitFrame)
        {
            BondCommand cmd = default;
            cmd.Verb = verb;
            cmd.Who = who;
            if (amount != 0)
            {
                cmd.Presence |= Has.Amount;
                cmd.Amount = amount;
            }
            if (frames != 0)
            {
                cmd.Presence |= Has.Frames;
                cmd.Frames = frames;
            }
            rt->Loop.Admit(ref cmd, ref ctx, BondArenaIds.IssuerTimeline, 10000, admitFrame);
        }
    }
}
