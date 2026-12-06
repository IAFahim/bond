using System;
using System.Collections.Generic;
using Bond;
using SA.Animation;
using Sv.Bond;
using Xunit;

namespace Bond.Integration.Tests
{
    public class SparseSaSnapshotTests
    {
        [Theory]
        [InlineData(0)]
        [InlineData(31)]
        [InlineData(68)]
        public void RestorePreservesExposedIdleLanesAndLongLivedHandles(int original)
        {
            var bridge = new SaBridgeState(new[] { 1f }, 69, 4, 8);
            bridge.CaptureSnapshot(99);
            Span<ClipState> row = bridge.StatesOf(original);
            ref int count = ref bridge.CountRef(original);
            row[3].Speed = -17.5f;
            bridge.CaptureSnapshot(100);
            int other = (original + 27) % 69;
            Span<ClipState> later = bridge.StatesOf(other);
            ref int laterCount = ref bridge.CountRef(other);
            later[2].Weight = 0.875f;
            var clip = ClipIndex.At(0, 1);
            Playback.Play(row, ref count, clip, PlayOptions.Default);
            Playback.Play(later, ref laterCount, clip, PlayOptions.Default);
            var edges = new List<Edge>();
            bridge.Step(0.1f, edges);
            Assert.Equal(2, edges.Count);
            Assert.Equal((uint)Math.Min(original, other), edges[0].Slot);
            Assert.Equal((uint)Math.Max(original, other), edges[1].Slot);
            bridge.CaptureSnapshot(101);

            Assert.True(bridge.RestoreSnapshot(99));
            Assert.Equal(0, count);
            Assert.Equal(0, laterCount);
            Assert.Equal(0f, row[3].Speed);
            Assert.Equal(0f, later[2].Weight);
            Assert.True(bridge.RestoreSnapshot(100));
            Assert.Equal(-17.5f, row[3].Speed);
            Assert.Equal(0f, later[2].Weight);
            Assert.Equal(0, count);
            Assert.True(bridge.RestoreSnapshot(101));
            Assert.Equal(1, count);
            Assert.Equal(1, laterCount);
            Assert.Equal(0.875f, later[2].Weight);
            edges.Clear();
            bridge.Step(0.1f, edges);
            Assert.Empty(edges);

            Assert.True(bridge.RestoreSnapshot(99));
            later[2].Weight = 0.375f;
            bridge.CaptureSnapshot(108);
            later[2].Weight = 0.25f;
            Assert.False(bridge.RestoreSnapshot(100));
            Assert.Equal(0.25f, later[2].Weight);
            Assert.True(bridge.RestoreSnapshot(108));
            Assert.Equal(0.375f, later[2].Weight);
            Assert.Equal(0f, row[3].Speed);
        }

        [Fact]
        public void DistinctRowWritersPublishTheirFullRangeBeforeTheFrameBarrier()
        {
            var bridge = new SaBridgeState(new[] { 1f }, 1024, 2, 8);
            System.Threading.Tasks.Parallel.For(0, 1024, i => bridge.StatesOf(i)[1].Weight = i + 0.25f);
            bridge.CaptureSnapshot(0);
            System.Threading.Tasks.Parallel.For(0, 1024, i => bridge.StatesOf(i)[1].Weight = 0f);
            Assert.True(bridge.RestoreSnapshot(0));
            for (int i = 0; i < 1024; i++) Assert.Equal(i + 0.25f, bridge.StatesOf(i)[1].Weight);
        }

        [Fact]
        public void EmptyBridgeRestoresWithoutAnyClipsOrRows()
        {
            var bridge = new SaBridgeState(Array.Empty<float>(), 0, 1, 8);
            bridge.CaptureSnapshot(0);
            bridge.Step(1f / 60f, null);
            Assert.True(bridge.RestoreSnapshot(0));
            Assert.False(bridge.RestoreSnapshot(8));
        }
    }
}
