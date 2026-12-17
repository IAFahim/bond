using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
using System.Runtime.Intrinsics.X86;
#endif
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
        readonly ulong[] previousPlaying;
        readonly ulong[] playingScratch;
        readonly bool compactPlaying;
        readonly Snapshot[] snapshots;
#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
        readonly bool streamDenseStates;
#endif

        int firstTouched, endTouched;

        struct Snapshot
        {
            public uint Frame;
            public bool Valid;
            public int First, Count;
            public ClipState[] States;
            public int[] Counts;
            public ulong[] PreviousPlaying;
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
            int catalogWords = (clips + 63) / 64;
            int compactWords = (Math.Min(32, MaxStatesPerEntity) + 3) / 4;
            compactPlaying = MaxStatesPerEntity <= 32 && catalogWords >= Math.Max(8, compactWords * 3);
            playingScratch = new ulong[compactPlaying ? compactWords : catalogWords];
            previousPlaying = new ulong[checked(TrackedEntities * playingScratch.Length)];
            snapshots = new Snapshot[SnapshotWindow];
#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
            streamDenseStates = UseStreamingDenseSnapshots(states.Length, SnapshotWindow);
#endif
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
                    var newPlaying = new ulong[capacity * words];
                    snap.States = newStates;
                    snap.Counts = newCounts;
                    snap.PreviousPlaying = newPlaying;
                }
#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
                if (streamDenseStates && rows == TrackedEntities)
                    StoreDenseHistory(states, snap.States);
                else
#endif
                    states.AsSpan(first * MaxStatesPerEntity, rows * MaxStatesPerEntity).CopyTo(snap.States);
                counts.AsSpan(first, rows).CopyTo(snap.Counts);
                previousPlaying.AsSpan(first * words, rows * words).CopyTo(snap.PreviousPlaying);
            }
            snap.Frame = frame;
            snap.First = first;
            snap.Count = rows;
            snap.Valid = true;
        }

#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
        static unsafe bool UseStreamingDenseSnapshots(int states, int window)
        {
            const long largeRingBytes = 48L * 1024 * 1024;
            long bytes = (long)states * sizeof(ClipState);
            return Avx.IsSupported && bytes >= 512L * 1024 && bytes >= (largeRingBytes + window - 1) / window;
        }

        static unsafe void StoreDenseHistory(ClipState[] source, ClipState[] destination)
        {
            long bytes = (long)source.Length * sizeof(ClipState);
            fixed (ClipState* s = source, d = destination)
            {
                byte* input = (byte*)s, output = (byte*)d;
                int prefix = (64 - (int)((nuint)output & 63)) & 63;
                if (prefix != 0) Buffer.MemoryCopy(input, output, bytes, prefix);
                long i = prefix;
                for (; i <= bytes - 64; i += 64)
                {
                    Avx.StoreAlignedNonTemporal((float*)(output + i), Avx.LoadVector256((float*)(input + i)));
                    Avx.StoreAlignedNonTemporal((float*)(output + i + 32), Avx.LoadVector256((float*)(input + i + 32)));
                }
                if (i != bytes) Buffer.MemoryCopy(input + i, output + i, bytes - i, bytes - i);
                Sse.StoreFence();
            }
        }
#endif

        public bool CanRestore(uint frame)
        {
            ref Snapshot snap = ref snapshots[frame % (uint)SnapshotWindow];
            return snap.Valid && snap.Frame == frame;
        }

        public bool RestoreSnapshot(uint frame)
        {
            ref Snapshot snap = ref snapshots[frame % (uint)SnapshotWindow];
            if (!snap.Valid || snap.Frame != frame) return false;
            int rows = snap.Count;
            if (rows == 0)
            {
                ClearRows(firstTouched, endTouched - firstTouched);
                return true;
            }

            int first = snap.First, end = first + rows;
            if (first != firstTouched) ClearRows(firstTouched, first - firstTouched);
            if (end != endTouched) ClearRows(end, endTouched - end);

            int words = playingScratch.Length;
            snap.States.AsSpan(0, rows * MaxStatesPerEntity).CopyTo(states.AsSpan(first * MaxStatesPerEntity));
            snap.Counts.AsSpan(0, rows).CopyTo(counts.AsSpan(first));
            snap.PreviousPlaying.AsSpan(0, rows * words).CopyTo(previousPlaying.AsSpan(first * words));
            return true;
        }

        void ClearRows(int first, int rows)
        {
            if (rows <= 0) return;
            Array.Clear(states, first * MaxStatesPerEntity, rows * MaxStatesPerEntity);
            Array.Clear(counts, first, rows);
            Array.Clear(previousPlaying, first * playingScratch.Length, rows * playingScratch.Length);
        }

        public void Step(float deltaTime, List<Edge> outEdges)
        {
            if (compactPlaying)
            {
                StepCompact(deltaTime, outEdges);
                return;
            }

            int words = playingScratch.Length;
            if (words == 1)
            {
                StepSingleWord(deltaTime, outEdges);
                return;
            }
            for (int entity = firstTouched; entity < endTouched; entity++)
            {
                ref int count = ref counts[entity];
                if (count > 0)
                {
                    Span<ClipState> entityStates = Row(entity);
                    Playback.Step(entityStates, ref count, Durations, deltaTime);
                    Array.Clear(playingScratch, 0, words);
                    for (int i = 0; i < count; i++)
                    {
                        ClipState state = entityStates[i];
                        if (IsActive(in state, entityStates, count))
                        {
                            int clip = state.Clip.Value;
                            playingScratch[clip >> 6] |= 1UL << (clip & 63);
                        }
                    }
                }

                int offset = entity * words;
                for (int word = 0; word < words; word++)
                {
                    ulong current = count > 0 ? playingScratch[word] : 0;
                    ulong changed = current ^ previousPlaying[offset + word];
                    while (changed != 0)
                    {
                        int bit = Bits.Tzcnt(changed);
                        changed &= changed - 1;
                        EdgeKind kind = (current & (1UL << bit)) != 0 ? EdgeKind.ClipStart : EdgeKind.ClipEnd;
                        outEdges?.Add(new Edge(kind, (ushort)(word * 64 + bit), (uint)entity));
                    }
                    previousPlaying[offset + word] = current;
                }
            }
        }

        void StepSingleWord(float deltaTime, List<Edge> outEdges)
        {
            ClipState[] stateArr = states;
            int[] countArr = counts;
            ulong[] prevArr = previousPlaying;
            float[] durations = Durations;
            int stride = MaxStatesPerEntity;
            int first = firstTouched;
            int end = endTouched;
            for (int entity = first; entity < end; entity++)
            {
                ref int count = ref countArr[entity];
                ulong current = 0;
                if (count > 0)
                {
                    int rowBase = entity * stride;
                    Span<ClipState> entityStates = stateArr.AsSpan(rowBase, stride);
                    Playback.Step(entityStates, ref count, durations, deltaTime);
                    int n = count;
                    if (n == 1)
                    {
                        ref ClipState st = ref stateArr[rowBase];
                        if (!st.Clip.IsNone && st.FadeRate >= 0f
                            && (st.Wrap != Wrap.Clamp || !(st.Speed >= 0f ? st.Phase >= 1f : st.Phase <= 0f)))
                            current = 1UL << st.Clip.Value;
                    }
                    else
                    {
                        for (int i = 0; i < n; i++)
                        {
                            ref ClipState st = ref stateArr[rowBase + i];
                            if (IsActive(in st, entityStates, n))
                                current |= 1UL << st.Clip.Value;
                        }
                    }
                }

                ulong prev = prevArr[entity];
                ulong changed = current ^ prev;
                if (changed != 0)
                {
                    if (outEdges != null)
                    {
                        while (changed != 0)
                        {
                            int bit = Bits.Tzcnt(changed);
                            changed &= changed - 1;
                            EdgeKind kind = (current & (1UL << bit)) != 0 ? EdgeKind.ClipStart : EdgeKind.ClipEnd;
                            outEdges.Add(new Edge(kind, (ushort)bit, (uint)entity));
                        }
                    }
                    prevArr[entity] = current;
                }
            }
        }

        void StepCompact(float deltaTime, List<Edge> outEdges)
        {
            Span<ushort> scratch = MemoryMarshal.Cast<ulong, ushort>(playingScratch.AsSpan());
            int words = playingScratch.Length;
            if (words == 1)
            {
                StepSingleWord(deltaTime, outEdges);
                return;
            }
            for (int entity = firstTouched; entity < endTouched; entity++)
            {
                ref int count = ref counts[entity];
                int live = 0;
                if (count > 0)
                {
                    Span<ClipState> row = Row(entity);
                    Playback.Step(row, ref count, Durations, deltaTime);
                    for (int i = 0; i < count; i++)
                        if (IsActive(in row[i], row, count))
                            live = InsertClipCode(scratch, live, (ushort)(row[i].Clip.Value + 1));
                }

                Span<ushort> prior = MemoryMarshal.Cast<ulong, ushort>(previousPlaying.AsSpan(entity * words, words));
                if ((live == 0 && prior[0] == 0) || (live == 1 && prior[0] == scratch[0] && prior[1] == 0)) continue;
                int priorCount = prior.IndexOf((ushort)0);
                if (priorCount < 0) priorCount = prior.Length;
                ReadOnlySpan<ushort> before = prior.Slice(0, priorCount), current = scratch.Slice(0, live);
                if (before.SequenceEqual(current)) continue;
                if (outEdges != null) EmitClipChanges((uint)entity, before, current, outEdges);
                current.CopyTo(prior);
                if (live < priorCount) prior.Slice(live, priorCount - live).Clear();
            }
        }

        static bool IsActive(in ClipState state, ReadOnlySpan<ClipState> row, int count)
            => !state.Clip.IsNone && state.FadeRate >= 0f && (count == 1
                ? state.Wrap != Wrap.Clamp || !(state.Speed >= 0f ? state.Phase >= 1f : state.Phase <= 0f)
                : !Playback.HasFinished(row, count, state.Layer, state.Clip));

        static int InsertClipCode(Span<ushort> codes, int count, ushort code)
        {
            int slot = count;
            while (slot > 0 && codes[slot - 1] > code) slot--;
            if (slot > 0 && codes[slot - 1] == code) return count;
            if (slot < count) codes.Slice(slot, count - slot).CopyTo(codes.Slice(slot + 1));
            codes[slot] = code;
            return count + 1;
        }

        static void EmitClipChanges(uint entity, ReadOnlySpan<ushort> before, ReadOnlySpan<ushort> after, List<Edge> output)
        {
            int i = 0, j = 0;
            while (i < before.Length || j < after.Length)
            {
                int oldCode = i < before.Length ? before[i] : int.MaxValue;
                int newCode = j < after.Length ? after[j] : int.MaxValue;
                if (oldCode == newCode) { i++; j++; }
                else if (oldCode < newCode) { output.Add(new Edge(EdgeKind.ClipEnd, (ushort)(oldCode - 1), entity)); i++; }
                else { output.Add(new Edge(EdgeKind.ClipStart, (ushort)(newCode - 1), entity)); j++; }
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
