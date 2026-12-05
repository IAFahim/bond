using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Bond;
using Bond.Unity.Sv;
using SA.Animation;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Bond.Unity.Sv.Sa
{
    public sealed class BondSaHostState
    {
        public readonly float[] Durations;
        public readonly int TrackedEntities;
        public readonly int MaxStatesPerEntity;
        public readonly int SnapshotWindow;

        private readonly ClipState[] _states;
        private readonly int[] _counts;
        private readonly ulong[] _prevPlayingMasks;
        private readonly Snapshot[] _snapshots;

        private sealed class Snapshot
        {
            public uint Frame;
            public bool Valid;
            public readonly ClipState[] States;
            public readonly int[] Counts;
            public readonly ulong[] PrevPlayingMasks;

            public Snapshot(int entities, int statesPerEntity)
            {
                States = new ClipState[entities * statesPerEntity];
                Counts = new int[entities];
                PrevPlayingMasks = new ulong[entities];
            }
        }

        public BondSaHostState(float[] durations = null, int trackedEntities = 256, int maxStatesPerEntity = 8, int snapshotWindow = 256)
        {
            Durations = durations ?? DefaultDurations();
            TrackedEntities = Math.Max(1, trackedEntities);
            MaxStatesPerEntity = Math.Max(1, maxStatesPerEntity);
            SnapshotWindow = Math.Max(8, snapshotWindow);

            _states = new ClipState[TrackedEntities * MaxStatesPerEntity];
            _counts = new int[TrackedEntities];
            _prevPlayingMasks = new ulong[TrackedEntities];
            _snapshots = new Snapshot[SnapshotWindow];
            for (int i = 0; i < SnapshotWindow; i++)
                _snapshots[i] = new Snapshot(TrackedEntities, MaxStatesPerEntity);
        }

        private static float[] DefaultDurations()
        {
            var d = new float[16];
            d[0] = 1.0f;
            d[1] = 0.5f;
            for (int i = 2; i < d.Length; i++) d[i] = 1.0f;
            return d;
        }

        public Span<ClipState> StatesOf(int entity) => _states.AsSpan(entity * MaxStatesPerEntity, MaxStatesPerEntity);

        public int CountOf(int entity) => (uint)entity < (uint)TrackedEntities ? _counts[entity] : 0;

        public ref int CountRef(int entity) => ref _counts[entity];

        public bool IsPlaying(int entity, ushort clipIndex)
        {
            if ((uint)entity >= (uint)TrackedEntities) return false;
            return Playback.IsPlaying(StatesOf(entity), _counts[entity], 0, ClipIndex.At(clipIndex, Durations.Length));
        }

        public float NormalizedTime(int entity, ushort clipIndex)
        {
            if ((uint)entity >= (uint)TrackedEntities) return 0f;
            return Playback.NormalizedTime(StatesOf(entity), _counts[entity], 0, ClipIndex.At(clipIndex, Durations.Length));
        }

        public void CaptureSnapshot(uint frame)
        {
            Snapshot snap = _snapshots[frame % (uint)SnapshotWindow];
            snap.Frame = frame;
            snap.Valid = true;
            Array.Copy(_states, snap.States, _states.Length);
            Array.Copy(_counts, snap.Counts, _counts.Length);
            Array.Copy(_prevPlayingMasks, snap.PrevPlayingMasks, _prevPlayingMasks.Length);
        }

        public bool CanRestore(uint frame)
        {
            Snapshot snap = _snapshots[frame % (uint)SnapshotWindow];
            return snap.Valid && snap.Frame == frame;
        }

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame))
                return false;
            Snapshot snap = _snapshots[frame % (uint)SnapshotWindow];

            Array.Copy(snap.States, _states, _states.Length);
            Array.Copy(snap.Counts, _counts, _counts.Length);
            Array.Copy(snap.PrevPlayingMasks, _prevPlayingMasks, _prevPlayingMasks.Length);
            return true;
        }

        public void Step(float deltaTime, List<Edge> outEdges)
        {
            for (int e = 0; e < TrackedEntities; e++)
            {
                if (_counts[e] == 0 && _prevPlayingMasks[e] == 0UL)
                    continue;

                Span<ClipState> entitySpan = StatesOf(e);
                if (_counts[e] > 0)
                    Playback.Step(entitySpan, ref _counts[e], Durations, deltaTime);

                ulong curr = 0UL;
                int c = _counts[e];
                for (int s = 0; s < c; s++)
                {
                    ClipState st = entitySpan[s];
                    if (!st.Clip.IsNone && st.Clip.Value < 64 && st.FadeRate >= 0f && !Playback.HasFinished(entitySpan, c, st.Layer, st.Clip))
                        curr |= 1UL << st.Clip.Value;
                }

                ulong prev = _prevPlayingMasks[e];
                ulong diff = curr ^ prev;
                if (diff != 0UL)
                {
                    for (int bit = 0; bit < 64; bit++)
                    {
                        ulong mask = 1UL << bit;
                        if ((diff & mask) == 0) continue;
                        EdgeKind kind = (curr & mask) != 0 ? EdgeKind.ClipStart : EdgeKind.ClipEnd;
                        outEdges?.Add(new Edge(kind, (ushort)bit, (uint)e));
                    }
                    _prevPlayingMasks[e] = curr;
                }
            }
        }
    }

    public struct BondSaHost : IHostOpHandler
    {
        public BondSaHostState State;

        public BondSaHost(BondSaHostState state)
        {
            State = state;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Handle(ref BondOp op, uint target)
        {
            if (State == null) return;
            int entity = target == BondIds.NoSlot ? 0 : (int)target;
            if ((uint)entity >= (uint)State.TrackedEntities) return;

            Span<ClipState> entitySpan = State.StatesOf(entity);
            ref int count = ref State.CountRef(entity);
            ClipIndex clip = ClipIndex.At(op.A, State.Durations.Length);

            switch ((byte)op.Kind)
            {
                case BondPorts.SaPlayClip:
                    if (!clip.IsNone)
                        Playback.Play(entitySpan, ref count, clip, PlayOptions.Default);
                    break;
                case BondPorts.SaTransition:
                    if (!clip.IsNone)
                    {
                        float fade = op.Amount > 0 ? op.Amount / 1000f : 0.2f;
                        Playback.CrossFade(entitySpan, ref count, clip, fade, PlayOptions.Default);
                    }
                    break;
                case BondPorts.SaStop:
                    if (!clip.IsNone)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            if (entitySpan[i].Clip.Is(clip))
                                entitySpan[i].FadeRate = -1000f;
                        }
                    }
                    else
                    {
                        Playback.Stop(entitySpan, ref count, 0, 0f);
                    }
                    break;
                case BondPorts.SaSetSpeed:
                {
                    float speed = op.Amount / 10000f;
                    for (int i = 0; i < count; i++)
                    {
                        if (op.A == ushort.MaxValue || entitySpan[i].Clip.Value == op.A)
                            entitySpan[i].Speed = speed;
                    }
                    break;
                }
            }
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class BondSvSaBridge : IBondHostBridge
    {
        public readonly BondSaHostState State;

        public BondSvSaBridge(BondSaHostState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public string Name => "com.sa.motion.unity";

        [UnityEngine.Scripting.Preserve]

        public static IBondHostBridge Create(int[] unitSlots, int historyFrames)
        {
            int maxSlot = 64;
            if (unitSlots != null)
            {
                for (int i = 0; i < unitSlots.Length; i++)
                    if (unitSlots[i] + 1 > maxSlot) maxSlot = unitSlots[i] + 1;
            }
            int window = Math.Max(64, historyFrames + 16);
            return new BondSvSaBridge(new BondSaHostState(trackedEntities: maxSlot, snapshotWindow: window));
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsSa((byte)op.Kind)) return;
            var host = new BondSaHost(State);
            host.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Step(deltaTime, outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public void Dispose()
        {
        }
    }
}
