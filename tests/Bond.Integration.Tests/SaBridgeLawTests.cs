using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Bond;
using SA.Animation;
using Sv.Bond;
using Xunit;

namespace Bond.Integration.Tests
{
    public class SaBridgeLawTests
    {
        sealed class ReferenceRows
        {
            public readonly ClipState[] States;
            public readonly int[] Counts;
            public readonly SortedSet<ushort>[] Playing;
            readonly int slots;

            public ReferenceRows(int entities, int slots)
            {
                this.slots = slots;
                States = new ClipState[entities * slots];
                Counts = new int[entities];
                Playing = new SortedSet<ushort>[entities];
                for (int e = 0; e < entities; e++) Playing[e] = new SortedSet<ushort>();
            }

            public Span<ClipState> Row(int entity) => States.AsSpan(entity * slots, slots);

            public ReferenceRows Copy()
            {
                var copy = new ReferenceRows(Counts.Length, slots);
                States.CopyTo(copy.States, 0);
                Counts.CopyTo(copy.Counts, 0);
                for (int e = 0; e < Counts.Length; e++) copy.Playing[e] = new SortedSet<ushort>(Playing[e]);
                return copy;
            }

            public List<(uint Slot, ushort Id, EdgeKind Kind)> Step(float[] durations, float deltaTime)
            {
                var edges = new List<(uint, ushort, EdgeKind)>();
                for (int e = 0; e < Counts.Length; e++)
                {
                    var now = new SortedSet<ushort>();
                    if (Counts[e] > 0)
                    {
                        Span<ClipState> row = Row(e);
                        Playback.Step(row, ref Counts[e], durations, deltaTime);
                        for (int i = 0; i < Counts[e]; i++)
                        {
                            ClipState state = row[i];
                            if (!state.Clip.IsNone && state.FadeRate >= 0f && !Playback.HasFinished(row, Counts[e], state.Layer, state.Clip))
                                now.Add(state.Clip.Value);
                        }
                    }
                    var changed = new SortedSet<ushort>(now);
                    changed.SymmetricExceptWith(Playing[e]);
                    foreach (ushort clip in changed)
                        edges.Add(((uint)e, clip, now.Contains(clip) ? EdgeKind.ClipStart : EdgeKind.ClipEnd));
                    Playing[e] = now;
                }
                return edges;
            }
        }

        static readonly int[] Catalogs = { 1, 2, 63, 64, 65, 130, 700, 4096 };
        static readonly int[] SlotCounts = { 1, 2, 3, 8 };
        static readonly int[] EntityCounts = { 1, 2, 5, 70 };
        static readonly float[] Speeds = { 1f, -1f, 0.5f, 2f, 0f, 7.25f };
        static readonly float[] Steps = { 1f / 60f, 0.25f, 0.5f, 0f, 1.5f };

        [Fact]
        public void StepEdgesStatesAndRestoreMatchAPerRowReferenceAcrossEveryPlayingSetLayout()
        {
            int cases = 0;
            for (ulong seed = 1; seed <= 160; seed++)
            {
                var random = new Random((int)seed);
                int clips = Catalogs[random.Next(Catalogs.Length)];
                int slots = SlotCounts[random.Next(SlotCounts.Length)];
                int entities = EntityCounts[random.Next(EntityCounts.Length)];
                int window = 8 << random.Next(2);
                var durations = new float[clips];
                for (int c = 0; c < clips; c++) durations[c] = 0.25f + random.Next(8) * 0.25f;
                cases += Play(seed, random, durations, entities, slots, window);
            }
            Assert.True(cases > 20000, cases + " checked steps");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(3)]
        public void ABridgeHoldsExactlyTheEntitiesItWasBuiltFor(int tracked)
        {
            var bridge = new SaBridgeState(new[] { 0.5f, 1f }, tracked, 2, 8);
            for (int e = 0; e < tracked; e++) Playback.Play(bridge.StatesOf(e), ref bridge.CountRef(e), new ClipIndex(1), PlayOptions.Default);
            Assert.Throws<ArgumentOutOfRangeException>(() => bridge.StatesOf(tracked));
            Assert.Equal(0, bridge.CountOf(tracked));
            var edges = new List<Edge>();
            bridge.Step(1f / 60f, edges);
            Assert.Equal(tracked, edges.Count);
            Assert.All(edges, edge => Assert.True(edge.Slot < (uint)tracked && edge.Kind == EdgeKind.ClipStart && edge.Id == 1));
        }

        static int Play(ulong seed, Random random, float[] durations, int entities, int slots, int window)
        {
            var bridge = new SaBridgeState(durations, entities, slots, window);
            var silent = new SaBridgeState(durations, entities, slots, window);
            var reference = new ReferenceRows(entities, slots);
            var history = new Dictionary<uint, ReferenceRows>();
            var edges = new List<Edge>();
            uint frame = 0;
            int checks = 0;
            string where = "";
            for (int turn = 0; turn < 240; turn++)
            {
                where = "seed " + seed + " turn " + turn + " clips " + durations.Length + " slots " + slots + " entities " + entities;
                int action = random.Next(100);
                if (action < 8)
                {
                    var options = Options(random);
                    var clip = new ClipIndex((ushort)random.Next(durations.Length));
                    for (int e = 0; e < entities; e++)
                        foreach (var target in new[] { bridge, silent })
                            Playback.Play(target.StatesOf(e), ref target.CountRef(e), clip, options);
                    for (int e = 0; e < entities; e++)
                        Playback.Play(reference.Row(e), ref reference.Counts[e], clip, options);
                }
                else if (action < 30)
                {
                    int e = random.Next(entities);
                    int kind = random.Next(5);
                    var clip = new ClipIndex((ushort)random.Next(durations.Length));
                    var options = Options(random);
                    float seconds = random.Next(3) * 0.2f;
                    byte layer = (byte)random.Next(3);
                    int deadSlot = random.Next(slots);
                    float value = random.Next(5) - 2.5f;
                    void Apply(Span<ClipState> row, ref int n)
                    {
                        switch (kind)
                        {
                            case 0: Playback.Play(row, ref n, clip, options); break;
                            case 1: Playback.CrossFade(row, ref n, clip, seconds, options); break;
                            case 2: Playback.Stop(row, ref n, layer, seconds); break;
                            case 3: if (n > 0) row[Math.Min(n, row.Length) - 1].Speed = value; break;
                            case 4: if (deadSlot >= n) row[deadSlot].Weight = value; break;
                        }
                    }
                    Apply(bridge.StatesOf(e), ref bridge.CountRef(e));
                    Apply(silent.StatesOf(e), ref silent.CountRef(e));
                    Apply(reference.Row(e), ref reference.Counts[e]);
                }
                else if (action < 40)
                {
                    bridge.CaptureSnapshot(frame);
                    silent.CaptureSnapshot(frame);
                    history[frame] = reference.Copy();
                }
                else if (action < 48 && history.Count > 0)
                {
                    uint target = frame - (uint)random.Next(Math.Min((int)frame + 1, window + 4));
                    bool kept = history.TryGetValue(target, out ReferenceRows saved) && Latest(history, target, window);
                    Assert.True(kept == bridge.RestoreSnapshot(target), where + " restore " + target);
                    Assert.True(kept == silent.RestoreSnapshot(target), where + " silent restore " + target);
                    if (kept)
                    {
                        reference = saved.Copy();
                        SameRows(bridge, reference, entities, where + " after restore " + target);
                        SameRows(silent, reference, entities, where + " silent after restore " + target);
                    }
                }
                else
                {
                    float deltaTime = Steps[random.Next(Steps.Length)];
                    edges.Clear();
                    bridge.Step(deltaTime, edges);
                    silent.Step(deltaTime, null);
                    var expected = reference.Step(durations, deltaTime);
                    Assert.True(Same(expected, edges), where + " edges expected " + Show(expected) + " got " + Show(edges));
                    Assert.All(edges, edge => Assert.Equal(BondIds.NoSlot, edge.Other));
                    SameRows(bridge, reference, entities, where + " after step");
                    SameRows(silent, reference, entities, where + " silent after step");
                    frame++;
                    checks++;
                }
            }
            return checks;
        }

        static bool Latest(Dictionary<uint, ReferenceRows> history, uint target, int window)
        {
            foreach (uint frame in history.Keys)
                if (frame != target && frame % (uint)window == target % (uint)window && frame > target) return false;
            return true;
        }

        static PlayOptions Options(Random random) => PlayOptions.Default
            .WithLayer((byte)random.Next(3))
            .WithWrap((Wrap)random.Next(3))
            .WithSpeed(Speeds[random.Next(Speeds.Length)]);

        static void SameRows(SaBridgeState bridge, ReferenceRows reference, int entities, string where)
        {
            for (int e = 0; e < entities; e++)
            {
                Assert.True(reference.Counts[e] == bridge.CountOf(e), where + " count of " + e);
                ReadOnlySpan<byte> expected = MemoryMarshal.AsBytes(reference.Row(e));
                ReadOnlySpan<byte> actual = MemoryMarshal.AsBytes(bridge.StatesOf(e));
                Assert.True(expected.SequenceEqual(actual), where + " bytes of row " + e);
            }
        }

        static bool Same(List<(uint Slot, ushort Id, EdgeKind Kind)> expected, List<Edge> actual)
        {
            if (expected.Count != actual.Count) return false;
            for (int i = 0; i < expected.Count; i++)
                if (expected[i].Slot != actual[i].Slot || expected[i].Id != actual[i].Id || expected[i].Kind != actual[i].Kind) return false;
            return true;
        }

        static string Show(List<(uint Slot, ushort Id, EdgeKind Kind)> edges)
            => string.Join(",", edges.ConvertAll(e => e.Slot + ":" + e.Id + ":" + e.Kind));

        static string Show(List<Edge> edges) => string.Join(",", edges.ConvertAll(e => e.Slot + ":" + e.Id + ":" + e.Kind));
    }
}
