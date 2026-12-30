using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Bond;
using SA.Animation;
using Sv.Bond;
using Xunit;

namespace Bond.Integration.Tests
{
    public class SaCatalogPlayingSetTests
    {
        [Fact]
        public void LargeCatalogKeepsExactOrderedEdgesAcrossLayersAndClampEndings()
        {
            var durations = new float[ushort.MaxValue];
            Array.Fill(durations, 1f);
            var bridge = new SaBridgeState(durations, 3, 8, 8);
            var edges = new List<Edge>();
            var low = new ClipIndex(0);
            var high = new ClipIndex(ushort.MaxValue - 1);
            var row = bridge.StatesOf(2);
            ref int count = ref bridge.CountRef(2);
            bridge.CaptureSnapshot(49);
            Playback.Play(row, ref count, high, PlayOptions.Default.WithLayer(2));
            Playback.Play(row, ref count, low, PlayOptions.Default.WithLayer(1));
            Playback.Play(row, ref count, high, PlayOptions.Default.WithLayer(0));
            bridge.Step(0.125f, edges);
            Assert.Equal(new[] { (2u, (ushort)0, EdgeKind.ClipStart), (2u, high.Value, EdgeKind.ClipStart) },
                edges.ConvertAll(e => (e.Slot, e.Id, e.Kind)));
            bridge.CaptureSnapshot(50);

            edges.Clear();
            Playback.Stop(row, ref count, 2, 0f);
            bridge.Step(0.125f, edges);
            Assert.Empty(edges);
            Playback.Stop(row, ref count, 0, 0f);
            bridge.Step(0.125f, null);
            bridge.Step(0.125f, edges);
            Assert.Empty(edges);

            Assert.True(bridge.RestoreSnapshot(50));
            Playback.Stop(row, ref count, 0, 0f);
            Playback.Stop(row, ref count, 1, 0f);
            Playback.Stop(row, ref count, 2, 0f);
            bridge.Step(0.125f, edges);
            Assert.Equal(new[] { (2u, (ushort)0, EdgeKind.ClipEnd), (2u, high.Value, EdgeKind.ClipEnd) },
                edges.ConvertAll(e => (e.Slot, e.Id, e.Kind)));

            foreach (float speed in new[] { 1f, -1f })
            {
                Assert.True(bridge.RestoreSnapshot(49));
                Playback.Play(row, ref count, high, PlayOptions.Default.WithWrap(Wrap.Clamp).WithSpeed(speed));
                row[0].Phase = 0.5f;
                edges.Clear();
                bridge.Step(0.25f, edges);
                Assert.Equal(EdgeKind.ClipStart, Assert.Single(edges).Kind);
                edges.Clear();
                bridge.Step(0.25f, edges);
                Assert.Equal(EdgeKind.ClipEnd, Assert.Single(edges).Kind);
                edges.Clear();
                bridge.Step(0.25f, edges);
                Assert.Empty(edges);
            }
        }

        [Theory]
        [InlineData(1, false)]
        [InlineData(1, true)]
        [InlineData(65, false)]
        [InlineData(65, true)]
        [InlineData(1025, false)]
        [InlineData(1025, true)]
        public void MirroredTwinsKeepClipPlayingUntilBothClampRowsFinish(int clips, bool mirroredFirst)
        {
            var durations = new float[clips];
            Array.Fill(durations, 1f);
            var bridge = new SaBridgeState(durations, 1, 8, 8);
            var edges = new List<Edge>();
            var row = bridge.StatesOf(0);
            ref int count = ref bridge.CountRef(0);
            float speed = mirroredFirst ? -1f : 1f;
            Playback.Play(row, ref count, new ClipIndex(0), PlayOptions.Default.WithWrap(Wrap.Clamp).WithSpeed(speed));
            row[0].Phase = 0.5f;
            row[0].MirrorFlag = mirroredFirst ? 1u : 0u;
            row[1] = row[0];
            row[1].MirrorFlag = mirroredFirst ? 0u : 1u;
            count = 2;
            bridge.Step(0f, edges);
            Assert.Equal(EdgeKind.ClipStart, Assert.Single(edges).Kind);
            bridge.CaptureSnapshot(10);

            row[0].Phase = speed > 0f ? 1f : 0f;
            edges.Clear();
            bridge.Step(0f, edges);
            Assert.Empty(edges);
            Assert.Equal(2, count);
            Assert.Equal(0.5f, row[1].Phase);
            Assert.NotEqual(row[0].MirrorFlag, row[1].MirrorFlag);
            bridge.CaptureSnapshot(11);

            row[1].Phase = row[0].Phase;
            bridge.Step(0f, edges);
            Assert.Equal(EdgeKind.ClipEnd, Assert.Single(edges).Kind);
            edges.Clear();
            bridge.Step(0f, edges);
            Assert.Empty(edges);

            Assert.True(bridge.RestoreSnapshot(11));
            Assert.Equal(0.5f, row[1].Phase);
            Assert.Equal(mirroredFirst ? 1u : 0u, row[0].MirrorFlag);
            Assert.Equal(mirroredFirst ? 0u : 1u, row[1].MirrorFlag);
            bridge.Step(0f, edges);
            Assert.Empty(edges);
            row[0].FadeRate = -8f;
            bridge.Step(0.125f, edges);
            Assert.Equal(1, count);
            Assert.Equal(mirroredFirst ? 0u : 1u, row[0].MirrorFlag);
            Assert.Empty(edges);

            Assert.True(bridge.RestoreSnapshot(10));
            Assert.Equal(2, count);
            Assert.Equal(0.5f, row[0].Phase);
            Assert.Equal(0.5f, row[1].Phase);
            bridge.Step(0f, edges);
            Assert.Empty(edges);
        }

        [Fact]
        public void FullPlayingRowNeedsNoTerminatorToRestoreOrEmitInClipOrder()
        {
            ushort[] ids = { 0, 63, 64, 127, 511, 1023, 2048, 4095 };
            byte[] arrival = { 7, 1, 6, 3, 4, 0, 5, 2 };
            var durations = new float[4096];
            Array.Fill(durations, 2f);
            var bridge = new SaBridgeState(durations, trackedEntities: 1, maxStatesPerEntity: ids.Length);
            var edges = new List<Edge>();
            var row = bridge.StatesOf(0);
            ref int count = ref bridge.CountRef(0);
            foreach (byte layer in arrival)
                Playback.Play(row, ref count, new ClipIndex(ids[layer]), PlayOptions.Default.WithLayer(layer));
            bridge.Step(0.25f, edges);
            Assert.Equal(ids, edges.ConvertAll(e => e.Id));
            bridge.CaptureSnapshot(23);
            foreach (byte layer in arrival) Playback.Stop(row, ref count, layer, 0f);
            edges.Clear();
            bridge.Step(0.25f, edges);
            Assert.Equal(ids, edges.ConvertAll(e => e.Id));
            Assert.All(edges, e => Assert.Equal(EdgeKind.ClipEnd, e.Kind));
            Assert.True(bridge.RestoreSnapshot(23));
            Assert.Equal(ids.Length, count);
            edges.Clear();
            bridge.Step(0.25f, edges);
            Assert.Empty(edges);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(8)]
        [InlineData(32)]
        public void LargeCatalogMatchesBitsetAcrossMixedHistoryAndWrap(int capacity)
        {
            const int entities = 17, window = 8, clips = 2049, steps = 71;
            const uint start = uint.MaxValue - 30;
            var durations = new float[clips];
            Array.Fill(durations, 1f);
            var first = new SaBridgeState(durations, entities, capacity, window);
            var second = new SaBridgeState(durations, entities, 33, window);
            var firstEdges = new List<Edge>();
            var secondEdges = new List<Edge>();
            var random = new Random(673 + capacity);
            var inputs = new (int row, ushort clip, byte layer, Wrap wrap, int op)[steps];
            for (int i = 0; i < inputs.Length; i++)
                inputs[i] = (i < 4 ? entities / 2 : random.Next(entities), (ushort)random.Next(clips),
                    (byte)random.Next(4), (Wrap)random.Next(3), random.Next(5));

            void Drive(SaBridgeState bridge, int i, bool corrected, List<Edge> output)
            {
                var input = inputs[i];
                int entity = input.row;
                var row = bridge.StatesOf(entity).Slice(0, capacity);
                ref int count = ref bridge.CountRef(entity);
                var options = PlayOptions.Default.WithLayer(input.layer).WithWrap(input.wrap).WithSpeed(i % 5 == 4 ? -1f : 1f);
                var clip = new ClipIndex(corrected ? (ushort)(clips - 1 - input.clip) : input.clip);
                if (input.op <= 1) Playback.Play(row, ref count, clip, options);
                else if (input.op <= 3) Playback.CrossFade(row, ref count, clip, 0.25f, options);
                else Playback.Stop(row, ref count, input.layer, 0f);
                bridge.Step(0.125f, i % 7 == 0 ? null : output);
            }

            void Advance(int i, bool corrected)
            {
                uint frame = unchecked(start + (uint)i);
                first.CaptureSnapshot(frame);
                second.CaptureSnapshot(frame);
                firstEdges.Clear();
                secondEdges.Clear();
                Drive(first, i, corrected, firstEdges);
                Drive(second, i, corrected, secondEdges);
                Assert.Equal(secondEdges, firstEdges);
                for (int e = 0; e < entities; e++) Assert.Equal(second.CountOf(e), first.CountOf(e));
            }

            for (int i = 0; i < steps; i++)
            {
                Advance(i, false);
                if (i < 5 || i % 5 != 1) continue;
                uint target = unchecked(start + (uint)(i - 4));
                Assert.True(first.RestoreSnapshot(target));
                Assert.True(second.RestoreSnapshot(target));
                for (int step = i - 4; step <= i; step++) Advance(step, step == i - 3);
            }

            for (int e = 0; e < entities; e++)
                Assert.True(MemoryMarshal.AsBytes(first.StatesOf(e)).SequenceEqual(MemoryMarshal.AsBytes(second.StatesOf(e).Slice(0, capacity))));
        }
    }
}
