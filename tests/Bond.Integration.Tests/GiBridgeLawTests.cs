using System;
using System.Collections.Generic;
using System.Linq;
using Bond;
using Sv.Bond;
using Xunit;
using GiGrid = global::Gi.Grid;
using GiLayer = global::Gi.Layer;
using GiStamp = global::Gi.Stamp;
using GiWorld = global::Gi.World;

namespace Bond.Integration.Tests
{
    [Collection(GiWorldsCollection.Name)]
    public class GiBridgeLawTests
    {
        const int GridPower = 6;
        const float GridSize = 64f;
        const ushort AreaId = 7;

        sealed class Model
        {
            public SortedDictionary<uint, (float X, float Y, sbyte Gain)> Sources = new SortedDictionary<uint, (float, float, sbyte)>();
            public float[] X, Y;
            public bool[] Tracked, InArea;

            public Model(int tracked)
            {
                X = new float[tracked];
                Y = new float[tracked];
                Tracked = new bool[tracked];
                InArea = new bool[tracked];
            }

            public Model Copy() => new Model(0)
            {
                Sources = new SortedDictionary<uint, (float, float, sbyte)>(Sources),
                X = (float[])X.Clone(),
                Y = (float[])Y.Clone(),
                Tracked = (bool[])Tracked.Clone(),
                InArea = (bool[])InArea.Clone(),
            };
        }

        sealed class Layout
        {
            public bool CoarseGridFirst;
            public ushort StampWidth, StampHeight;
            public const sbyte StampValue = 25;

            public byte Build(out byte grid, out byte layer, out byte stamp)
            {
                byte world = GiWorld.New();
                if (CoarseGridFirst) GiGrid.New(world, GridPower - 1, 0f, 0f, GridSize);
                grid = GiGrid.New(world, GridPower, 0f, 0f, GridSize);
                layer = GiLayer.New(world);
                stamp = GiStamp.Box(world, StampWidth, StampHeight, StampValue);
                GiWorld.Process(world);
                return world;
            }
        }

        sealed class Rebuilt : IDisposable
        {
            readonly byte world, grid, layer;

            public Rebuilt(Model model, Layout layout)
            {
                world = layout.Build(out grid, out layer, out byte stamp);
                foreach (var source in model.Sources.Values)
                    GiWorld.Place(world, layer, source.X, source.Y, stamp, source.Gain);
                GiWorld.Process(world);
            }

            public short At(float x, float y) => GiWorld.QueryAt(world, grid, layer, x, y);

            public void Dispose() => GiWorld.Free(world);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void StepEdgesFieldsAndRestoresMatchAWorldRebuiltFromTheSourceList(bool hostOwnsTheWorld, bool coarseGridFirst)
        {
            int checkedSteps = 0;
            for (int seed = 1; seed <= 160; seed++)
                checkedSteps += Play(seed, hostOwnsTheWorld, coarseGridFirst);
            Assert.True(checkedSteps > 14000, checkedSteps + " checked steps");
        }

        static GiBridgeState Bridge(bool hostOwnsTheWorld, Layout layout, short threshold, int tracked, int maxSources, int window, out BorrowedGiHistory host)
        {
            host = null;
            if (!hostOwnsTheWorld)
                return GiBridgeState.WithOwnWorld(AreaId, threshold, 10, tracked, maxSources, window, GridPower, GridSize, layout.StampWidth, layout.StampHeight, Layout.StampValue);
            byte world = layout.Build(out byte grid, out byte layer, out byte stamp);
            host = new BorrowedGiHistory(world, Math.Max(8, window));
            return new GiBridgeState(world, grid, layer, stamp, AreaId, threshold, 10, tracked, maxSources, window, host);
        }

        static int Play(int seed, bool hostOwnsTheWorld, bool coarseGridFirst)
        {
            var random = new Random(seed);
            int tracked = new[] { 1, 3, 17, 64 }[random.Next(4)];
            int maxSources = new[] { 1, 2, 4, 9 }[random.Next(4)];
            int window = 8 << random.Next(2);
            short threshold = new short[] { 1, 10, 30, 400 }[random.Next(4)];
            var layout = new Layout
            {
                CoarseGridFirst = coarseGridFirst,
                StampWidth = (ushort)(1 + 2 * random.Next(3)),
                StampHeight = (ushort)(1 + 2 * random.Next(3)),
            };
            uint keySpan = (uint)(2 * maxSources + 2);

            using var bridge = Bridge(hostOwnsTheWorld, layout, threshold, tracked, maxSources, window, out BorrowedGiHistory host);
            using var silent = Bridge(hostOwnsTheWorld, layout, threshold, tracked, maxSources, window, out BorrowedGiHistory silentHost);
            using var ownedByHost = host;
            using var silentOwnedByHost = silentHost;
            Assert.Equal(hostOwnsTheWorld, !bridge.OwnsWorld);
            Assert.Equal(coarseGridFirst, bridge.GridId != 0);
            var model = new Model(tracked);
            var history = new Dictionary<uint, Model>();
            var edges = new List<Edge>();
            var probes = new (float X, float Y)[12];
            uint frame = 0;
            int steps = 0;
            float Coordinate() => random.Next(256) / 4f;

            for (int turn = 0; turn < 200; turn++)
            {
                string where = "seed " + seed + " turn " + turn + " tracked " + tracked + " sources " + maxSources + " threshold " + threshold + " stamp " + layout.StampWidth + "x" + layout.StampHeight;
                int action = random.Next(100);
                if (action < 28)
                {
                    uint key = (uint)random.Next((int)keySpan);
                    float x = Coordinate(), y = Coordinate();
                    sbyte gain = (sbyte)random.Next(-40, 41);
                    bool known = model.Sources.TryGetValue(key, out var source);
                    switch (random.Next(4))
                    {
                        case 0:
                            bridge.PlaceOrUpdate(key, x, y, gain);
                            silent.PlaceOrUpdate(key, x, y, gain);
                            if (known || model.Sources.Count < maxSources) model.Sources[key] = (x, y, gain);
                            break;
                        case 1:
                            bridge.MoveSource(key, x, y);
                            silent.MoveSource(key, x, y);
                            if (known) model.Sources[key] = (x, y, source.Gain);
                            break;
                        case 2:
                            bridge.SetGain(key, gain);
                            silent.SetGain(key, gain);
                            if (known) model.Sources[key] = (source.X, source.Y, gain);
                            break;
                        default:
                            bridge.RemoveSource(key);
                            silent.RemoveSource(key);
                            model.Sources.Remove(key);
                            break;
                    }
                }
                else if (action < 38)
                {
                    int entity = random.Next(-1, tracked + 1);
                    float x = Coordinate(), y = Coordinate();
                    bridge.SetEntityPosition(entity, x, y);
                    silent.SetEntityPosition(entity, x, y);
                    if ((uint)entity < (uint)tracked)
                    {
                        model.X[entity] = x;
                        model.Y[entity] = y;
                        model.Tracked[entity] = true;
                    }
                }
                else if (action < 48)
                {
                    bridge.CaptureSnapshot(frame);
                    silent.CaptureSnapshot(frame);
                    history[frame] = model.Copy();
                }
                else if (action < 54 && history.Count > 0)
                {
                    uint target = frame - (uint)random.Next(Math.Min((int)frame + 1, window + 4));
                    bool kept = history.TryGetValue(target, out Model saved) && Latest(history, target, window);
                    Assert.True(kept == bridge.CanRestore(target), where + " can restore " + target);
                    Assert.True(kept == bridge.RestoreSnapshot(target), where + " restore " + target);
                    Assert.True(kept == silent.RestoreSnapshot(target), where + " silent restore " + target);
                    if (kept) model = saved.Copy();
                }
                else
                {
                    edges.Clear();
                    bridge.Step(edges);
                    silent.Step(null);
                    var expected = new List<(EdgeKind, ushort, uint)>();
                    using (var rebuilt = new Rebuilt(model, layout))
                    {
                        for (int e = 0; e < tracked; e++)
                        {
                            short value = model.Tracked[e] ? rebuilt.At(model.X[e], model.Y[e]) : (short)0;
                            Assert.True(value == bridge.QueryEntity(e), where + " entity " + e + " reads " + bridge.QueryEntity(e) + ", rebuilt world reads " + value);
                            if (!model.Tracked[e]) continue;
                            bool nowIn = value >= threshold;
                            if (nowIn != model.InArea[e])
                                expected.Add((nowIn ? EdgeKind.AreaEnter : EdgeKind.AreaLeave, AreaId, (uint)e));
                            model.InArea[e] = nowIn;
                        }
                        int p = 0;
                        foreach (var source in model.Sources.Values.Take(probes.Length / 2))
                            probes[p++] = (source.X, source.Y);
                        while (p < probes.Length)
                            probes[p++] = (Coordinate(), Coordinate());
                        foreach (var (x, y) in probes)
                        {
                            short want = rebuilt.At(x, y);
                            Assert.True(want == bridge.QueryAt(x, y), where + " field at " + x + "," + y + " is " + bridge.QueryAt(x, y) + ", rebuilt world has " + want);
                            Assert.True(want == silent.QueryAt(x, y), where + " silent field at " + x + "," + y);
                        }
                    }
                    var actual = edges.ConvertAll(edge => (edge.Kind, edge.Id, edge.Slot));
                    Assert.True(expected.SequenceEqual(actual), where + " edges expected " + Show(expected) + " got " + Show(actual));
                    Assert.All(edges, edge => Assert.Equal(BondIds.NoSlot, edge.Other));
                    frame++;
                    steps++;
                }
            }
            return steps;
        }

        static bool Latest(Dictionary<uint, Model> history, uint target, int window)
        {
            foreach (uint frame in history.Keys)
                if (frame > target && frame % (uint)window == target % (uint)window) return false;
            return true;
        }

        static string Show(List<(EdgeKind Kind, ushort Id, uint Slot)> edges)
            => string.Join(",", edges.ConvertAll(e => e.Slot + ":" + e.Kind));
    }
}
