using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bond;
using SA.Animation;
using Sv.Bond;
using Xunit;

namespace Bond.Integration.Tests
{
    public class DenseSaSnapshotTests
    {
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
