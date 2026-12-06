using System;
using System.Collections.Generic;
using System.Threading;
using Bond;
using SA.Animation;

namespace Sv.Bond
{
    public class SaBridgeState
    {
        public readonly float[] Durations;
        public readonly int TrackedEntities;
        public readonly int MaxStatesPerEntity;
        public readonly int SnapshotWindow;

        readonly ClipState[] states;
        readonly int[] counts;
        readonly ulong[] prevPlayingMasks;
        readonly ulong[] playingScratch;
        readonly Snapshot[] snapshots;

        int firstTouched, endTouched;

        struct Snapshot
        {
            public uint Frame;
            public bool Valid;
            public int First, Count;
            public ClipState[] States;
            public int[] Counts;
            public ulong[] PrevPlayingMasks;
        }

        public SaBridgeState(float[] durations, int trackedEntities = 64, int maxStatesPerEntity = 8, int snapshotWindow = 256)
        {
            Durations = durations ?? throw new ArgumentNullException(nameof(durations));
            TrackedEntities = trackedEntities;
            MaxStatesPerEntity = Math.Max(1, maxStatesPerEntity);
            SnapshotWindow = Math.Max(8, snapshotWindow);

            states = new ClipState[TrackedEntities * MaxStatesPerEntity];
            counts = new int[TrackedEntities];
            int clips = Math.Min(Durations.Length, ushort.MaxValue);
            playingScratch = new ulong[(clips + 63) / 64];
            prevPlayingMasks = new ulong[checked(TrackedEntities * playingScratch.Length)];
            snapshots = new Snapshot[SnapshotWindow];
            firstTouched = TrackedEntities;
        }

        public Span<ClipState> StatesOf(int entity)
        {
            if ((uint)entity >= (uint)TrackedEntities) throw new ArgumentOutOfRangeException(nameof(entity));
            Touch(entity);
            return Row(entity);
        }

        Span<ClipState> Row(int entity) => states.AsSpan(entity * MaxStatesPerEntity, MaxStatesPerEntity);

        void Touch(int entity)
        {
            int seen = Volatile.Read(ref firstTouched);
            while (entity < seen)
            {
                int old = Interlocked.CompareExchange(ref firstTouched, entity, seen);
                if (old == seen) break;
                seen = old;
            }
            seen = Volatile.Read(ref endTouched);
            while (entity >= seen)
            {
                int old = Interlocked.CompareExchange(ref endTouched, entity + 1, seen);
                if (old == seen) break;
                seen = old;
            }
        }

        public int CountOf(int entity)
        {
            return (uint)entity < (uint)TrackedEntities ? counts[entity] : 0;
        }

        public ref int CountRef(int entity)
        {
            ref int count = ref counts[entity];
            Touch(entity);
            return ref count;
        }

        public bool IsPlaying(int entity, ushort clipIndex)
        {
            if ((uint)entity >= (uint)TrackedEntities) return false;
            return Playback.IsPlaying(Row(entity), counts[entity], 0, ClipIndex.At(clipIndex, Durations.Length));
        }

        public float NormalizedTime(int entity, ushort clipIndex)
        {
            if ((uint)entity >= (uint)TrackedEntities) return 0f;
            return Playback.NormalizedTime(Row(entity), counts[entity], 0, ClipIndex.At(clipIndex, Durations.Length));
        }

        public void CaptureSnapshot(uint frame)
        {
            ref Snapshot snap = ref snapshots[frame % (uint)SnapshotWindow];
            int first = firstTouched;
            int rows = Math.Max(0, endTouched - first);
            int words = playingScratch.Length;
            if (rows != 0)
            {
                if (snap.Counts == null || snap.Counts.Length < rows)
                {
                    int previous = snap.Counts?.Length ?? 0;
                    int capacity = Math.Max(rows, previous > TrackedEntities / 2 ? TrackedEntities : 2 * previous);
                    var newStates = new ClipState[capacity * MaxStatesPerEntity];
                    var newCounts = new int[capacity];
                    var newMasks = new ulong[capacity * words];
                    snap.States = newStates;
                    snap.Counts = newCounts;
                    snap.PrevPlayingMasks = newMasks;
                }
                Array.Copy(states, first * MaxStatesPerEntity, snap.States, 0, rows * MaxStatesPerEntity);
                Array.Copy(counts, first, snap.Counts, 0, rows);
                Array.Copy(prevPlayingMasks, first * words, snap.PrevPlayingMasks, 0, rows * words);
            }
            snap.Frame = frame;
            snap.First = first;
            snap.Count = rows;
            snap.Valid = true;
        }

        public bool CanRestore(uint frame)
        {
            ref Snapshot snap = ref snapshots[frame % (uint)SnapshotWindow];
            return snap.Valid && snap.Frame == frame;
        }

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame)) return false;
            ref Snapshot snap = ref snapshots[frame % (uint)SnapshotWindow];
            int first = snap.First, rows = snap.Count, words = playingScratch.Length;
            if (rows == 0)
            {
                ClearRows(firstTouched, endTouched - firstTouched);
            }
            else
            {
                ClearRows(firstTouched, first - firstTouched);
                ClearRows(first + rows, endTouched - (first + rows));
                Array.Copy(snap.States, 0, states, first * MaxStatesPerEntity, rows * MaxStatesPerEntity);
                Array.Copy(snap.Counts, 0, counts, first, rows);
                Array.Copy(snap.PrevPlayingMasks, 0, prevPlayingMasks, first * words, rows * words);
            }
            return true;
        }

        void ClearRows(int first, int rows)
        {
            if (rows <= 0) return;
            Array.Clear(states, first * MaxStatesPerEntity, rows * MaxStatesPerEntity);
            Array.Clear(counts, first, rows);
            Array.Clear(prevPlayingMasks, first * playingScratch.Length, rows * playingScratch.Length);
        }

        public void Step(float deltaTime, List<Edge> outEdges)
        {
            int words = playingScratch.Length;
            for (int entity = firstTouched; entity < endTouched; entity++)
            {
                if (counts[entity] > 0)
                {
                    Span<ClipState> entityStates = Row(entity);
                    Playback.Step(entityStates, ref counts[entity], Durations, deltaTime);
                    Array.Clear(playingScratch, 0, words);
                    int count = counts[entity];
                    for (int i = 0; i < count; i++)
                    {
                        ClipState state = entityStates[i];
                        if (!state.Clip.IsNone && state.FadeRate >= 0f && !Playback.HasFinished(entityStates, count, state.Layer, state.Clip))
                        {
                            int clip = state.Clip.Value;
                            playingScratch[clip >> 6] |= 1UL << (clip & 63);
                        }
                    }
                }

                int offset = entity * words;
                for (int word = 0; word < words; word++)
                {
                    ulong current = counts[entity] > 0 ? playingScratch[word] : 0;
                    ulong changed = current ^ prevPlayingMasks[offset + word];
                    while (changed != 0)
                    {
                        int bit = Bits.Tzcnt(changed);
                        changed &= changed - 1;
                        EdgeKind kind = (current & (1UL << bit)) != 0 ? EdgeKind.ClipStart : EdgeKind.ClipEnd;
                        outEdges?.Add(new Edge(kind, (ushort)(word * 64 + bit), (uint)entity));
                    }
                    prevPlayingMasks[offset + word] = current;
                }
            }
        }
    }

    public sealed class SaHostBridge : IHostBridge
    {
        public readonly SaBridgeState State;

        public SaHostBridge(SaBridgeState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public string Name => "sa";

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsSa((byte)op.Kind)) return;
            var host = new SaMotionBridge(State);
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

    public struct SaMotionBridge : IHostOpHandler
    {
        public SaBridgeState State;

        public SaMotionBridge(SaBridgeState state)
        {
            State = state;
        }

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
}
