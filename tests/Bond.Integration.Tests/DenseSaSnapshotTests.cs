using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bond;
using SA.Animation;
using Sv.Bond;
using Xunit;

namespace Bond.Integration.Tests
{
    [Collection(AllocationCollection.Name)]
    public class DenseSaSnapshotTests
    {
        [Fact]
        public void AUniformCrowdUsesLessThanOnePercentOfDenseHistoryAndReusesItsRing()
        {
            const int entities = 4096, slots = 8, frames = 64;
            var bridge = new SaBridgeState(new[] { 1f }, entities, slots, frames);
            for (int e = 0; e < entities; e++)
                Playback.Play(bridge.StatesOf(e), ref bridge.CountRef(e), new ClipIndex(0), PlayOptions.Default);
            bridge.Step(0.125f, null);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (uint frame = 0; frame < frames; frame++) bridge.CaptureSnapshot(frame);
            long stored = GC.GetAllocatedBytesForCurrentThread() - start;
            int rowBytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(bridge.StatesOf(0)).Length;
            Assert.True(stored * 100 < (long)entities * rowBytes * frames, stored + " history bytes");
            start = GC.GetAllocatedBytesForCurrentThread();
            for (uint frame = frames; frame < 2 * frames; frame++) bridge.CaptureSnapshot(frame);
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - start);
            bridge.StatesOf(entities - 1)[slots - 1].Speed = -1f;
            bridge.CaptureSnapshot(2 * frames);
            Assert.True(bridge.RestoreSnapshot(2 * frames - 1));
            Assert.Equal(0f, bridge.StatesOf(entities - 1)[slots - 1].Speed);
            Assert.True(bridge.RestoreSnapshot(2 * frames));
            Assert.Equal(-1f, bridge.StatesOf(entities - 1)[slots - 1].Speed);
        }

        [Fact]
        public void SharedRowsRestoreInactiveBytesCountsAndPlayingHistoryThroughRingReuse()
        {
            const int first = 2, last = 66;
            var bridge = new SaBridgeState(new[] { 2f }, last + 2, 8, 8);
            var edges = new List<Edge>();
            for (int e = first; e <= last; e++)
            {
                Span<ClipState> state = bridge.StatesOf(e);
                Playback.Play(state, ref bridge.CountRef(e), new ClipIndex(0), PlayOptions.Default);
                state[^1].Weight = -0f;
                state[0].MirrorFlag = 1u;
            }
            bridge.Step(0.25f, edges);
            Assert.Equal(last - first + 1, edges.Count);
            bridge.CaptureSnapshot(0);
            Span<ClipState> middle = bridge.StatesOf(34);
            ref int count = ref bridge.CountRef(34);
            middle[^1].Weight = 0f;
            middle[0].MirrorFlag = 0u;
            bridge.CaptureSnapshot(1);
            middle[^1].Weight = -0f;
            middle[0].MirrorFlag = 1u;
            count = 0;
            bridge.CaptureSnapshot(2);
            bridge.Step(0f, null);
            count = 1;
            bridge.CaptureSnapshot(3);
            Assert.True(bridge.RestoreSnapshot(0));
            Assert.Equal(1, count);
            Assert.Equal(0.125f, middle[0].Phase);
            Assert.Equal(1u, middle[0].MirrorFlag);
            Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(middle[^1].Weight));
            edges.Clear();
            bridge.Step(0f, edges);
            Assert.Empty(edges);
            Assert.True(bridge.RestoreSnapshot(1));
            Assert.Equal(0, BitConverter.SingleToInt32Bits(middle[^1].Weight));
            Assert.Equal(0u, middle[0].MirrorFlag);
            Assert.True(bridge.RestoreSnapshot(2));
            Assert.Equal(0, count);
            Assert.True(bridge.RestoreSnapshot(3));
            bridge.Step(0f, edges);
            Assert.Equal(34u, Assert.Single(edges).Slot);
            Assert.Equal(EdgeKind.ClipStart, edges[0].Kind);
            bridge.CaptureSnapshot(9);
            middle[0].Speed = -3f;
            bridge.CaptureSnapshot(8);
            Assert.False(bridge.RestoreSnapshot(0));
            Assert.True(bridge.RestoreSnapshot(9));
            Assert.Equal(1f, middle[0].Speed);
            Assert.True(bridge.RestoreSnapshot(8));
            Assert.Equal(-3f, middle[0].Speed);
        }

        [Fact]
        public void RepeatedSingleClipStepsMatchIndependentStepsIncludingFadesAndChangedSpeeds()
        {
            const int entities = 97;
            var durations = new[] { 1f, 0.5f };
            var bridge = new SaBridgeState(durations, entities);
            var edges = new List<Edge>();
            var reference = new ClipState[entities];
            for (int e = 0; e < entities; e++)
            {
                var row = bridge.StatesOf(e);
                Playback.Play(row, ref bridge.CountRef(e), new ClipIndex((ushort)(e / 50)), PlayOptions.Default);
                if (e >= 4 && e < 20) row[0].FadeRate = -8f;
                if (e > 0 && e % 17 == 0) row[0].Speed = -2f;
                row[0].MirrorFlag = e % 7 == 0 ? 1u : 0u;
                reference[e] = row[0];
            }
            bridge.Step(0.25f, edges);
            int expectedEdges = 0;
            for (int e = 0; e < entities; e++)
            {
                int count = 1;
                Playback.Step(reference.AsSpan(e, 1), ref count, durations, 0.25f);
                Assert.Equal(count, bridge.CountOf(e));
                Assert.Equal(reference[e], bridge.StatesOf(e)[0]);
                if (count == 0) continue;
                Assert.Equal((uint)e, edges[expectedEdges].Slot);
                Assert.Equal(reference[e].Clip.Value, edges[expectedEdges++].Id);
            }
            Assert.Equal(expectedEdges, edges.Count);

            edges.Clear();
            bridge.StatesOf(1)[1].Speed = -9f;
            bridge.StatesOf(3)[0].Speed = reference[3].Speed = 0.5f;
            long before = GC.GetAllocatedBytesForCurrentThread();
            bridge.Step(0.25f, edges);
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Empty(edges);
            Assert.Equal(-9f, bridge.StatesOf(1)[1].Speed);
            for (int e = 0; e < entities; e++)
            {
                int count = e >= 4 && e < 20 ? 0 : 1;
                Playback.Step(reference.AsSpan(e, 1), ref count, durations, 0.25f);
                Assert.Equal(count, bridge.CountOf(e));
                Assert.Equal(reference[e], bridge.StatesOf(e)[0]);
            }
        }

        [Fact]
        public void ScrambledRewindPreservesDenseAndOlderPartialImagesThroughBorrowedHandles()
        {
            const int entities = 4096, statesPerEntity = 8, window = 64, middle = entities / 2;
            const uint sparse = uint.MaxValue - 1, dense = uint.MaxValue, edited = 0;
            var clips = new float[129];
            Array.Fill(clips, 2f);
            var bridge = new SaBridgeState(clips, entities, statesPerEntity, window);

            Span<ClipState> center = bridge.StatesOf(middle);
            ref int centerCount = ref bridge.CountRef(middle);
            center[^1].Speed = -0.75f;
            bridge.CaptureSnapshot(sparse);

            Span<ClipState> first = bridge.StatesOf(0), last = bridge.StatesOf(entities - 1);
            ref int firstCount = ref bridge.CountRef(0);
            ref int lastCount = ref bridge.CountRef(entities - 1);
            Parallel.For(0, entities, e =>
            {
                var row = bridge.StatesOf(e);
                Playback.Play(row, ref bridge.CountRef(e), ClipIndex.At((e % 3) * 64, clips.Length), PlayOptions.Default);
                row[0].Speed = 0.5f + (e % 31) / 32f;
                row[0].MirrorFlag = (uint)(e & 1);
                for (int i = 1; i < row.Length; i++) row[i].Speed = -e - i / 8f;
            });
            var edges = new List<Edge>(entities);
            bridge.Step(1f / 60f, edges);
            Assert.Equal(entities, edges.Count);
            float densePhase = last[0].Phase;
            bridge.CaptureSnapshot(dense);

            Playback.Stop(first, ref firstCount, 0, 0f);
            Playback.Play(last, ref lastCount, ClipIndex.At(128, clips.Length), PlayOptions.Default);
            last[^1].Speed = -0.125f;
            bridge.CaptureSnapshot(edited);

            Assert.True(bridge.RestoreSnapshot(sparse));
            Assert.Equal(0, firstCount);
            Assert.Equal(0, lastCount);
            Assert.Equal(0, centerCount);
            Assert.Equal(0f, first[^1].Speed);
            Assert.Equal(0f, last[^1].Speed);
            Assert.Equal(-0.75f, center[^1].Speed);
            Assert.True(bridge.RestoreSnapshot(edited));
            Assert.Equal(0, firstCount);
            Assert.Equal(1, lastCount);
            Assert.Equal(128, last[0].Clip.Value);
            Assert.Equal(-0.125f, last[^1].Speed);
            edges.Clear();
            bridge.Step(1f / 60f, edges);
            Assert.Collection(edges,
                e => { Assert.Equal(0u, e.Slot); Assert.Equal(0, e.Id); Assert.Equal(EdgeKind.ClipEnd, e.Kind); },
                e => { Assert.Equal((uint)entities - 1, e.Slot); Assert.Equal(0, e.Id); Assert.Equal(EdgeKind.ClipEnd, e.Kind); },
                e => { Assert.Equal((uint)entities - 1, e.Slot); Assert.Equal(128, e.Id); Assert.Equal(EdgeKind.ClipStart, e.Kind); });

            Assert.True(bridge.RestoreSnapshot(dense));
            Assert.Equal(1, firstCount);
            Assert.Equal(1, lastCount);
            Assert.Equal(densePhase, last[0].Phase);
            for (int e = 0; e < entities; e++)
            {
                var row = bridge.StatesOf(e);
                Assert.Equal((e % 3) * 64, row[0].Clip.Value);
                Assert.Equal(0.5f + (e % 31) / 32f, row[0].Speed);
                Assert.Equal((uint)(e & 1), row[0].MirrorFlag);
                for (int i = 1; i < row.Length; i++) Assert.Equal(-e - i / 8f, row[i].Speed);
            }
            edges.Clear();
            bridge.Step(1f / 60f, edges);
            Assert.Empty(edges);

            Assert.True(bridge.RestoreSnapshot(sparse));
            last[^1].Speed = -0.25f;
            bridge.CaptureSnapshot(sparse - window);
            Assert.False(bridge.RestoreSnapshot(sparse));
            Assert.True(bridge.RestoreSnapshot(sparse - window));
            Assert.Equal(-0.25f, last[^1].Speed);
        }
    }
}
