using System;
using System.Collections.Generic;
using Bond;
using Bond.Author;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using HostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(AllocationCollection.Name)]
    public sealed class InputHistoryTests
    {
        sealed class Driver : BondDriver<HostKernels, NoHostOpHandler>
        {
            public Action<uint> AfterObserve;

            public Driver(BondLoop bond, FrameLoop<HostKernels> loop, ulong hash)
                : base(bond, loop, maxEdges: 1024, maxRemoteOps: 64) => PackHash = hash;

            public void Scene(Edge edge) => InjectSceneEdge(edge);

            protected override void Observed(uint frame) => AfterObserve?.Invoke(frame);
        }

        sealed class Peer : IDisposable
        {
            public BondLoop Bond;
            public readonly FrameLoop<HostKernels> Loop;
            public readonly Driver Driver;
            public readonly uint Hero;
            public readonly uint Foe;

            public Peer(HostPack pack, LiveBondTables live)
            {
                BondConfig config = BondConfig.Default;
                config.KeepBack = 64;
                Bond = BondLoop.Create(config, live.Tables);
                Loop = new FrameLoop<HostKernels>(pack, new HostOptions { EntityCapacity = 64, FramesPerEpoch = 8, Workers = 1 });
                Driver = new Driver(Bond, Loop, live.Output.PackHash);
                Hero = (uint)Loop.Spawn(0);
                Foe = (uint)Loop.Spawn(0);
            }

            public void Dispose()
            {
                Driver.Dispose();
                Loop.Dispose();
                Bond.Dispose();
            }
        }

        [Fact]
        public void SceneTransitionsKeepTheirFrameAndSlotsAcrossReplayWithPendingPhysics()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var peer = new Peer(pack, live);
            var driver = peer.Driver;
            for (int i = 0; i < 16; i++) driver.Tick();
            uint first = peer.Bond.NextFrame;
            var seen = new List<(uint Frame, EdgeKind Kind, ushort Id, uint Slot, uint Other)>();
            driver.AfterObserve = frame =>
            {
                foreach (Edge edge in driver.ObservedEdges)
                    if (edge.Kind == EdgeKind.TriggerEnter || edge.Kind == EdgeKind.ContactLeave)
                        seen.Add((frame, edge.Kind, edge.Id, edge.Slot, edge.Other));
            };
            driver.Scene(new Edge(EdgeKind.TriggerEnter, 2, peer.Hero, peer.Foe));
            driver.Tick();
            driver.Tick();
            driver.Scene(new Edge(EdgeKind.ContactLeave, 3, peer.Foe));
            Assert.True(driver.RewindAndReplay(first, first + 2, out _));
            driver.Tick();
            driver.Tick();
            Assert.Equal(3, seen.Count);
            Assert.Equal((first, EdgeKind.TriggerEnter, (ushort)2, peer.Hero, peer.Foe), seen[0]);
            Assert.Equal(seen[0], seen[1]);
            Assert.Equal((first + 2, EdgeKind.ContactLeave, (ushort)3, peer.Foe, BondIds.NoSlot), seen[2]);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(16)]
        [InlineData(64)]
        [InlineData(0)]
        public void LoadedDriverAllocatesNoManagedBytesAfterTheInputWindowWarms(int batch)
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var peer = new Peer(pack, live);
            for (int i = 0; i < 512; i++)
                DriveLoaded(peer, batch);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2048; i++)
                DriveLoaded(peer, batch);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0L, bytes);
            Assert.InRange(peer.Driver.InputFramesKept, 1, 128);
            Assert.Equal(FrameResult.Ok, peer.Driver.LastApply);
            Assert.Equal(FrameResult.Ok, peer.Driver.LastObserve);
        }

        static void DriveLoaded(Peer peer, int batch)
        {
            int count = batch != 0 ? batch : (peer.Bond.NextFrame % 8) switch
            {
                0 or 4 => 0,
                1 or 2 or 3 => 1,
                5 => 7,
                6 => 16,
                _ => 63,
            };
            for (int i = count - 1; i >= 0; i--)
                peer.Driver.InjectInput((ushort)i, (i & 1) == 0 ? peer.Hero : peer.Foe, peer.Hero);
            peer.Driver.Tick();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(17)]
        public void ReplayingWithPendingInputsAllocatesNoManagedBytesAfterWarmup(int waiting)
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var peer = new Peer(pack, live);
            while (peer.Bond.NextFrame < 512)
                DriveLoaded(peer, 16);
            for (int i = 0; i < 64; i++)
                ReplayLoaded(peer, waiting);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
                ReplayLoaded(peer, waiting);
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        static void ReplayLoaded(Peer peer, int waiting)
        {
            for (ushort input = 0; input < waiting; input++)
                peer.Driver.InjectInput((ushort)(100 + input), peer.Hero);
            uint resume = peer.Bond.NextFrame;
            if (!peer.Driver.RewindAndReplay(resume - 32, resume, out uint at) || at != resume - 32)
                throw new InvalidOperationException(peer.Driver.RefusedBy);

            DriveLoaded(peer, 16);
            int seen = 0;
            foreach (Edge edge in peer.Driver.ObservedEdges)
                if (edge.Kind == EdgeKind.Input && edge.Id >= 100)
                    seen++;
            if (seen != waiting)
                throw new InvalidOperationException("Pending input reached the wrong frame.");
            for (int i = 1; i < 8; i++)
                DriveLoaded(peer, 16);
        }

        [Fact]
        public void ExpiredBuffersReuseWithoutStaleInputsAndReinjectionAppendsToRetainedFrames()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var peer = new Peer(pack, live);
            const int horizon = 640;
            var expected = new List<Edge>[horizon];
            for (uint f = 0; f < horizon; f++)
                expected[f] = new List<Edge>();
            peer.Driver.AfterObserve = frame => CheckInputs(peer, expected[frame]);

            while (peer.Bond.NextFrame < horizon)
            {
                uint frame = peer.Bond.NextFrame;
                int count = (frame & 63) switch
                {
                    0 or 8 => 0,
                    49 => 300,
                    _ => (int)(frame * 7 % 23),
                };
                Append(peer, expected[frame], frame, count);
                peer.Driver.Tick();
            }
            Assert.True(peer.Bond.Input.BaseFrame > 0);
            Assert.False(peer.Driver.TryGoBack(1, out _));

            const uint start = horizon - 32;
            for (int replay = 0; replay < 3; replay++)
            {
                Assert.True(peer.Driver.TryGoBack(start + 1, out uint at), peer.Driver.RefusedBy);
                Assert.Equal(start, at);
                for (uint f = start; f < start + 4; f++)
                {
                    Append(peer, expected[f], f + (uint)replay * 3, 5 + replay * 8);
                    peer.Driver.Tick();
                }
                while (peer.Bond.NextFrame < horizon)
                    peer.Driver.Tick();
                Assert.True(peer.Driver.RewindAndReplay(start, horizon, out at), peer.Driver.RefusedBy);
                Assert.Equal(start, at);
            }
        }

        static void Append(Peer peer, List<Edge> expected, uint salt, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                uint slot = (i % 3) == 0 ? peer.Hero : peer.Foe;
                uint other = (i % 5) == 0 ? peer.Hero : BondIds.NoSlot;
                ushort symbol = (ushort)((i + salt) % 13);
                expected.Add(new Edge(EdgeKind.Input, symbol, slot, other));
                peer.Driver.InjectInput(symbol, slot, other);
            }
        }

        static void CheckInputs(Peer peer, List<Edge> expected)
        {
            expected.Sort((left, right) =>
            {
                int cmp = left.Slot.CompareTo(right.Slot);
                if (cmp != 0) return cmp;
                cmp = left.Id.CompareTo(right.Id);
                return cmp != 0 ? cmp : left.Other.CompareTo(right.Other);
            });
            int i = 0;
            foreach (Edge edge in peer.Driver.ObservedEdges)
            {
                if (edge.Kind != EdgeKind.Input) continue;
                Assert.InRange(i, 0, expected.Count - 1);
                Assert.Equal(expected[i].Id, edge.Id);
                Assert.Equal(expected[i].Slot, edge.Slot);
                Assert.Equal(expected[i++].Other, edge.Other);
            }
            Assert.Equal(expected.Count, i);
        }

        [Fact]
        public void TwoLatePacketsWithBusyInputHistoryMatchOnTimeAcrossJournalWraps()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var onTime = new Peer(pack, live);
            using var late = new Peer(pack, live);
            byte[] packet = new byte[4096];
            int length = 0;
            const uint correction1 = 280, correction2 = 536;
            for (uint frame = 0; frame < 640; frame++)
            {
                if (frame == correction1 || frame == correction2)
                {
                    var context = BondContext.Empty(frame);
                    context.Speaker = onTime.Hero;
                    context.Target = onTime.Foe;
                    var hit = new BondCommand
                    {
                        Verb = (ushort)live.VerbIndex("hit"), Who = Who.MyTarget, Presence = Has.Amount, Amount = 11,
                    };
                    Assert.Equal(Verdict.Accepted, onTime.Bond.Admit(ref hit, ref context, 1, 10000, frame).Verdict);
                    length = onTime.Driver.ExportFramePacket(frame, packet, out int count);
                    Assert.True(length > 0);
                    Assert.True(count > 0);
                }

                if (frame == correction1 + 24 || frame == correction2 + 24)
                {
                    onTime.Driver.InjectInput(65535, onTime.Hero, onTime.Foe);
                    late.Driver.InjectInput(65535, late.Hero, late.Foe);
                    Assert.True(late.Driver.ImportFramePacket(packet.AsSpan(0, length), out uint at), late.Driver.RefusedBy);
                    Assert.Equal(frame - 24, at);
                    Assert.Equal(frame, late.Bond.NextFrame);
                    Assert.True(late.Driver.ImportFramePacket(packet.AsSpan(0, length), out _));
                    Assert.Equal(onTime.Bond.StateHash(), late.Bond.StateHash());
                    Assert.Equal(onTime.Loop.LastDigest, late.Loop.LastDigest);
                }

                DriveLoaded(onTime, 0);
                DriveLoaded(late, 0);
                if (frame < correction1 || (frame >= correction1 + 24 && frame < correction2) || frame >= correction2 + 24)
                {
                    Assert.Equal(onTime.Bond.StateHash(), late.Bond.StateHash());
                    Assert.Equal(onTime.Loop.LastDigest, late.Loop.LastDigest);
                    ReadOnlySpan<Edge> sent = onTime.Driver.ObservedEdges;
                    ReadOnlySpan<Edge> received = late.Driver.ObservedEdges;
                    Assert.Equal(sent.Length, received.Length);
                    for (int i = 0; i < sent.Length; i++)
                    {
                        Assert.Equal(sent[i].Id, received[i].Id);
                        Assert.Equal(sent[i].Kind, received[i].Kind);
                        Assert.Equal(sent[i].Slot, received[i].Slot);
                        Assert.Equal(sent[i].Other, received[i].Other);
                    }
                }
            }
        }

        [Fact]
        public void NestedReplayFromObservedKeepsEachCallersPendingBatchOnItsOwnFrame()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            using var peer = new Peer(pack, live);
            while (peer.Bond.NextFrame < 40)
                DriveLoaded(peer, 1);

            bool nested = false;
            int seenOuter = 0, seenInner = 0;
            peer.Driver.AfterObserve = frame =>
            {
                foreach (Edge edge in peer.Driver.ObservedEdges)
                {
                    if (edge.Kind != EdgeKind.Input) continue;
                    if (edge.Id == 42) { Assert.Equal(40u, frame); seenOuter++; }
                    if (edge.Id == 43) { Assert.Equal(32u, frame); seenInner++; }
                }
                if (frame != 31 || nested) return;
                nested = true;
                peer.Driver.InjectInput(43, peer.Foe);
                Assert.True(peer.Driver.RewindAndReplay(24, 32, out uint at), peer.Driver.RefusedBy);
                Assert.Equal(24u, at);
            };

            peer.Driver.InjectInput(42, peer.Hero);
            Assert.False(peer.Driver.RewindAndReplay(41, 41, out _));
            Assert.Equal("the future", peer.Driver.RefusedBy);
            Assert.True(peer.Driver.RewindAndReplay(24, 40, out uint outer), peer.Driver.RefusedBy);
            Assert.Equal(24u, outer);
            Assert.True(nested);
            Assert.Equal(1, seenInner);
            Assert.Equal(0, seenOuter);
            peer.Driver.Tick();
            Assert.Equal(1, seenOuter);
        }
    }
}
