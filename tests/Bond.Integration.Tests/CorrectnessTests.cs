using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;
using Bond.Gen;
using Bond.Lego;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(GiWorldsCollection.Name)]
    public unsafe class CorrectnessTests
    {
        [Fact]
        public void MissingBridgeSnapshotRefusesBeforeEitherWorldRewinds()
        {
            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                var bridge = new LatestOnlyBridge();
                driver.AddBridge(bridge);
                loop.Spawn(0);
                while (bond.NextFrame < 4)
                    driver.Tick();
                ulong digest = loop.Digest();
                ulong state = bond.StateHash();

                Assert.False(driver.TryGoBack(1, out _));
                Assert.Equal(bridge.Name, driver.RefusedBy);
                Assert.Equal(4u, bond.NextFrame);
                Assert.Equal(4L, loop.World.Frame);
                Assert.Equal(3u, bridge.Latest);
                Assert.Equal(digest, loop.Digest());
                Assert.Equal(state, bond.StateHash());
            }
            finally
            {
                bond.Dispose();
            }
        }

        sealed class LatestOnlyBridge : IHostBridge
        {
            public uint Latest { get; private set; }
            public string Name => "latest only";
            public void Handle(ref BondOp op, uint target) { }
            public void CaptureSnapshot(uint frame) => Latest = frame;
            public void Step(uint frame, float deltaTime, List<Edge> outEdges) { }
            public bool RestoreSnapshot(uint frame) => frame == Latest;
            public void Dispose() { }
        }

        [Fact]
        public void ForeignPackPacketIsRejectedBeforeAddingAnyCommand()
        {
            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var source = BondLoop.Create(BondConfig.Default, tables.Tables);
            var receiver = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                Span<byte> packet = stackalloc byte[512];
                var op = new BondOp { Kind = OpKind.Send, Frame = 0, Target = 0, Mask = BondIds.NoMask };
                Assert.Equal(JournalAdd.Ok, source.AddRemote(&op, 1));
                const ulong localPack = 42;
                int length = BondWire.WriteFrame(source, 0, localPack + 1, packet, out int count);
                Assert.Equal(1, count);

                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(receiver, loop) { PackHash = localPack };
                Assert.False(driver.ImportFramePacket(packet.Slice(0, length), out uint frame));
                Assert.Equal(0u, frame);
                Assert.Equal(0, receiver.Input.Used);

                length = BondWire.WriteFrame(source, 0, localPack, packet, out _);
                Assert.True(driver.ImportFramePacket(packet.Slice(0, length), out _));
                Assert.Equal(1, receiver.Input.Used);
            }
            finally
            {
                source.Dispose();
                receiver.Dispose();
            }
        }

        [Fact]
        public void BorrowedGiWithoutOwnerKeepsAllocationIndependentOfWindow()
        {
            static long Cost(int window)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                using var bridge = new GiBridgeState(0, 0, 0, 0, snapshotWindow: window);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                Assert.Equal(window, bridge.SnapshotWindow);
                foreach (uint frame in new uint[] { 0, 1, 256, uint.MaxValue })
                {
                    bridge.CaptureSnapshot(frame);
                    Assert.False(bridge.CanRestore(frame));
                    Assert.False(bridge.RestoreSnapshot(frame));
                }
                bridge.Dispose();
                bridge.CaptureSnapshot(0);
                Assert.False(bridge.CanRestore(0));
                return bytes;
            }

            Cost(8);
            Assert.InRange(Math.Abs(Cost(256) - Cost(8)), 0, 256);
        }

        [Fact]
        public void BorrowedGiRestoreDoesNotDeleteAnExternalSource()
        {
            byte world = Gi.World.New();
            try
            {
                byte grid = Gi.Grid.New(world, 6, 0f, 0f, 64f);
                byte layer = Gi.Layer.New(world);
                byte stamp = Gi.Stamp.Box(world, 3, 3, 25);
                Gi.World.Place(world, layer, 16f, 16f, stamp, 10, out var placed);
                Assert.Equal(Gi.World.WriteStatus.Applied, placed);
                Gi.World.Process(world);
                using var bridge = new GiBridgeState(world, grid, layer, stamp);
                short before = bridge.QueryAt(16f, 16f);
                Assert.True(before > 0);
                bridge.CaptureSnapshot(0);
                Assert.False(bridge.RestoreSnapshot(0));
                Assert.Equal(before, bridge.QueryAt(16f, 16f));

                var (_, pack) = TestArenaHelper.LoadLegoPack();
                using var tables = new BondGeneratedTables();
                var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
                try
                {
                    using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                    using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                    driver.AddBridge(new GiHostBridge(bridge));
                    driver.Tick();
                    driver.Tick();
                    ulong sv = loop.Digest();
                    ulong state = bond.StateHash();

                    Assert.False(driver.TryGoBack(0, out _));
                    Assert.Contains("borrowed world requires an owner snapshot hook", driver.RefusedBy);
                    Assert.Equal(2L, loop.World.Frame);
                    Assert.Equal(2u, bond.NextFrame);
                    Assert.Equal(sv, loop.Digest());
                    Assert.Equal(state, bond.StateHash());
                    Assert.Equal(before, bridge.QueryAt(16f, 16f));
                }
                finally
                {
                    bond.Dispose();
                }
            }
            finally
            {
                Gi.World.Free(world);
            }
        }

        [Fact]
        public void LegoStunSendsItsAmountAndNeverDealsPhysicalDamage()
        {
            using var tables = new BondGeneratedTables();
            var names = default(GeneratedRuleNames);
            Assert.True(names.Find(NameKind.Verb, Encoding.UTF8.GetBytes("stun"), out uint verb));
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                var (_, pack) = TestArenaHelper.LoadLegoPack();
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop);
                int target = loop.Spawn(0);
                int hp = loop.Read(target, (int)Intrinsic.Health);
                var command = new BondCommand { Verb = (ushort)verb, Who = Who.MyTarget, Presence = Has.Amount, Amount = 50 };
                var ctx = BondContext.Empty(0);
                ctx.Target = (uint)target;
                Assert.Equal(Verdict.Accepted, bond.Admit(ref command, ref ctx, 0, 10000, 0).Verdict);
                session.Tick();
                int ticks = loop.Read(target, (int)Intrinsic.StunTicks);
                Assert.InRange(ticks, 49, 50);
                Assert.Equal(hp, loop.Read(target, (int)Intrinsic.Health));
                Assert.Equal(0, bond.Ledger.LiveCount);
                for (int frame = 1; frame <= 60; frame++)
                {
                    Assert.True(loop.Send(target, Sv.EffectKey.NoSource, 0, (int)Channel.Tick, 1));
                    session.Tick();
                }
                Assert.Equal(0, loop.Read(target, (int)Intrinsic.StunTicks));
                Assert.Equal(hp, loop.Read(target, (int)Intrinsic.Health));
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HeldRuleRoundTripsThroughExactTextAndWords(bool once)
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            var config = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = LiveTables.Build(plan, config);
            var names = new PackRuleNames(plan.Schema, config, live.Output.VerbIndexByName);
            const string input = """
                { "rules": [
                    { "name": "while_stunned", "when": { "event": "Stunned" }, "then": [{ "verb": "boost_power", "amount": 10 }], "hold": "while" }
                ] }
                """;
            var row = Assert.Single(BondRuleRows.Load(input, ref names, ref live.Tables));
            Assert.True(row.Ok);
            var on = row.Rule.On;
            if (once) on.Flags |= ReactorFlags.Once;
            Assert.Equal(ReactorFlags.Held | (once ? ReactorFlags.Once : ReactorFlags.None), on.Flags);
            Span<byte> exact = stackalloc byte[512];
            TextResult written = RuleText.Write(ref on, exact, ref names);
            Assert.True(written.Ok);
            Assert.True(RuleText.Parse(exact.Slice(0, written.Position), ref names, out ReactorDef parsed).Ok);
            Assert.True(RuleWords.Write(ref on, ref names, out string words).Ok);
            Assert.True(RuleWords.Parse(words, ref names, out ReactorDef fromWords).Ok);
            Assert.EndsWith(once ? " ONCE HELD" : " HELD", Encoding.UTF8.GetString(exact.Slice(0, written.Position)));
            Assert.EndsWith(once ? ", only once, until the trigger ends." : ", until the trigger ends.", words);
            Assert.True(RuleForm.Same(ref on, ref parsed));
            Assert.True(RuleForm.Same(ref on, ref fromWords));

            string json = "{ \"rules\": [" + BondRuleRows.Write("held", ref on, ref names) + "] }";
            var readBack = Assert.Single(BondRuleRows.Load(json, ref names, ref live.Tables));
            Assert.True(readBack.Ok);
            Assert.Equal(RuleForm.Hash(ref on), readBack.Rule.Hash);
        }

        sealed class PreparingBridge : IHostBridge
        {
            public string Name => "prepare test";
            public bool Refuse { get; set; }
            public void Handle(ref BondOp op, uint target) { }
            public void CaptureSnapshot(uint frame) { }
            public void Step(uint frame, float deltaTime, List<Edge> edges) { }
            public bool CanRestore(uint frame) => true;
            public bool PrepareRestore(uint frame) => !Refuse;
            public bool RestoreSnapshot(uint frame) => true;
            public void Dispose() { }
        }

        sealed class CountingBridge : IHostBridge
        {
            public string Name => "counting test";
            public bool FailCommit, ThrowInCommit;
            public string ThrowAt;
            public InvalidOperationException Fault;
            public int At, Before, Committed, Cancelled, Open, Replays, SeenAtReplayEnd;
            public void Handle(ref BondOp op, uint target) { }
            public void CaptureSnapshot(uint frame) { }
            public void Step(uint frame, float deltaTime, List<Edge> edges) => At = (int)frame + 1;
            public bool CanRestore(uint frame) => true;
            public bool PrepareRestore(uint frame)
            {
                FailAt(nameof(PrepareRestore));
                Before = At;
                At = (int)frame;
                return true;
            }
            public bool CommitRestore(uint frame)
            {
                Committed++;
                return ThrowInCommit ? throw new InvalidOperationException("broken on purpose") : !FailCommit;
            }
            public bool RestoreSnapshot(uint frame) => true;
            public void CancelRestore() { At = Before; Cancelled++; FailAt(nameof(CancelRestore)); }
            public void BeginReplay()
            {
                FailAt(nameof(BeginReplay));
                Open++;
            }
            public void EndReplay()
            {
                Open--;
                Replays++;
                SeenAtReplayEnd = At;
                FailAt(nameof(EndReplay));
            }
            void FailAt(string phase)
            {
                if (phase != ThrowAt) return;
                Fault = new InvalidOperationException(phase);
                throw Fault;
            }
            public void Dispose() { }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OnceSvAndBondWentBackNoBridgeIsPutForwardAgain(bool throws)
        {
            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                CountingBridge first = new(), broken = new() { FailCommit = !throws, ThrowInCommit = throws }, last = new();
                driver.AddBridge(first);
                driver.AddBridge(broken);
                driver.AddBridge(last);
                loop.Spawn(0);
                for (int i = 0; i < 5; i++) driver.Tick();
                Assert.Contains(broken.Name, Assert.Throws<InvalidOperationException>(() => driver.TryGoBack(2, out _)).Message);
                Assert.Equal((2L, 2u), (loop.World.Frame, bond.NextFrame));
                Assert.Equal((2, 2, 2), (first.At, broken.At, last.At));
                Assert.Equal(0, first.Cancelled + broken.Cancelled + last.Cancelled);
                Assert.Equal((1, 1, 1), (first.Committed, broken.Committed, last.Committed));

                broken.FailCommit = broken.ThrowInCommit = false;
                for (int i = 0; i < 3; i++) driver.Tick();
                Assert.Equal(0, first.Replays);
                Assert.True(driver.RewindAndReplay(3, 5, out _), driver.RefusedBy);
                Assert.Equal((1, 5, 0), (first.Replays, first.SeenAtReplayEnd, first.Open));
                Assert.False(driver.RewindAndReplay(9, 9, out _));
                Assert.Equal(0, first.Open);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Theory]
        [InlineData(nameof(CountingBridge.BeginReplay), false)]
        [InlineData(nameof(CountingBridge.BeginReplay), true)]
        [InlineData(nameof(CountingBridge.PrepareRestore), false)]
        [InlineData(nameof(CountingBridge.PrepareRestore), true)]
        [InlineData(nameof(CountingBridge.EndReplay), false)]
        [InlineData(nameof(CountingBridge.EndReplay), true)]
        public void ABridgeExceptionLeavesWaitingInputsForExactlyOneLiveFrame(string phase, bool cleanupThrows)
        {
            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                var earlier = new CountingBridge();
                driver.AddBridge(earlier);
                var bridge = new CountingBridge { ThrowAt = phase };
                var cleanup = new CountingBridge { ThrowAt = cleanupThrows ? nameof(CountingBridge.EndReplay) : null };
                driver.AddBridge(cleanup);
                driver.AddBridge(bridge);
                uint hero = (uint)loop.Spawn(0);
                uint foe = (uint)loop.Spawn(0);
                for (int i = 0; i < 5; i++) driver.Tick();
                driver.InjectInput(42, hero, foe);
                driver.InjectInput(43, foe, hero);
                var fault = Assert.Throws<InvalidOperationException>(() => driver.RewindAndReplay(2, 5, out _));
                Assert.Same(bridge.Fault, fault);
                Assert.Equal(phase, fault.Message);
                Assert.Equal(0, cleanup.Open);
                Assert.Equal(cleanupThrows, cleanup.Fault != null);
                cleanup.ThrowAt = null;
                Assert.Equal(0, earlier.Open);
                Assert.Equal(0, bridge.Open);
                Assert.Equal(5u, bond.NextFrame);
                bridge.ThrowAt = null;
                Assert.True(driver.RewindAndReplay(1, 5, out _), driver.RefusedBy);
                foreach (Edge edge in driver.ObservedEdges)
                    Assert.NotEqual(EdgeKind.Input, edge.Kind);
                driver.Tick();
                var inputs = new List<(ushort, uint, uint)>();
                foreach (Edge edge in driver.ObservedEdges)
                    if (edge.Kind == EdgeKind.Input) inputs.Add((edge.Id, edge.Slot, edge.Other));
                Assert.Equal(new[] { ((ushort)42, hero, foe), ((ushort)43, foe, hero) }, inputs);
                driver.Tick();
                foreach (Edge edge in driver.ObservedEdges)
                    Assert.NotEqual(EdgeKind.Input, edge.Kind);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AThrowingCancellationStillRestoresOlderBridgesAndLeavesTheNextInputBatchIntact(bool throwInPrepare)
        {
            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                var first = new CountingBridge();
                var broken = new CountingBridge { ThrowAt = nameof(CountingBridge.CancelRestore) };
                var last = new CountingBridge { ThrowAt = nameof(CountingBridge.PrepareRestore) };
                var refusal = new PreparingBridge { Refuse = !throwInPrepare };
                driver.AddBridge(first);
                driver.AddBridge(broken);
                driver.AddBridge(refusal);
                driver.AddBridge(last);
                uint hero = (uint)loop.Spawn(0);
                for (int i = 0; i < 5; i++) driver.Tick();
                for (ushort id = 1; id <= 257; id++) driver.InjectInput(id, hero);
                var failure = Assert.Throws<InvalidOperationException>(() => driver.RewindAndReplay(2, 5, out _));
                Assert.NotNull(broken.Fault);
                Assert.Same(throwInPrepare ? last.Fault : broken.Fault, failure);
                Assert.Equal((5u, 5, 1, 1, 0), (bond.NextFrame, first.At, first.Cancelled, broken.Cancelled, last.Cancelled));
                Assert.Equal((0, 0, 0), (first.Open, broken.Open, last.Open));
                refusal.Refuse = false;
                broken.ThrowAt = last.ThrowAt = null;
                Assert.True(driver.RewindAndReplay(1, 5, out _), driver.RefusedBy);
                foreach (Edge edge in driver.ObservedEdges)
                    Assert.NotEqual(EdgeKind.Input, edge.Kind);
                driver.Tick();
                var seen = new HashSet<ushort>();
                foreach (Edge edge in driver.ObservedEdges)
                {
                    if (edge.Kind != EdgeKind.Input) continue;
                    Assert.Equal(hero, edge.Slot);
                    Assert.InRange(edge.Id, (ushort)1, (ushort)257);
                    Assert.True(seen.Add(edge.Id));
                }
                Assert.Equal(257, seen.Count);
                driver.Tick();
                foreach (Edge edge in driver.ObservedEdges)
                    Assert.NotEqual(EdgeKind.Input, edge.Kind);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void ThrowingCommitKeepsWaitingInputsUntilReplayFinishes()
        {
            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                var bridge = new CountingBridge { ThrowInCommit = true };
                driver.AddBridge(bridge);
                uint hero = (uint)loop.Spawn(0);
                uint foe = (uint)loop.Spawn(0);
                for (int i = 0; i < 5; i++) driver.Tick();
                driver.InjectInput(42, hero, foe);
                driver.InjectInput(42, hero, hero);
                var failure = Assert.Throws<InvalidOperationException>(() => driver.RewindAndReplay(2, 5, out _));
                Assert.Equal("broken on purpose", failure.InnerException.Message);
                Assert.Equal((2u, 1, 0), (bond.NextFrame, bridge.Replays, bridge.Open));

                bridge.ThrowInCommit = false;
                Assert.True(driver.RewindAndReplay(1, 5, out _), driver.RefusedBy);
                foreach (Edge edge in driver.ObservedEdges)
                    Assert.NotEqual(EdgeKind.Input, edge.Kind);
                for (int frame = 5; frame <= 6; frame++)
                {
                    driver.Tick();
                    var targets = new List<uint>();
                    foreach (Edge edge in driver.ObservedEdges)
                    {
                        if (edge.Kind != EdgeKind.Input) continue;
                        Assert.Equal((hero, (ushort)42), (edge.Slot, edge.Id));
                        targets.Add(edge.Other);
                    }
                    Assert.Equal(frame == 5 ? new[] { hero, foe } : Array.Empty<uint>(), targets);
                }
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void BorrowedGiPreparesTheOwnersWorldBeforeSvOrBondRewinds()
        {
            using var owner = new BorrowedGiHistory(Gi.World.New(), 16);
            byte grid = Gi.Grid.New(owner.World, 6, 0f, 0f, 64f);
            byte layer = Gi.Layer.New(owner.World);
            byte stamp = Gi.Stamp.Box(owner.World, 3, 3, 25);
            var external = Gi.World.Place(owner.World, layer, 16f, 16f, stamp, 10, out var placed);
            Assert.Equal(Gi.World.WriteStatus.Applied, placed);
            using var bridge = new GiBridgeState(owner.World, grid, layer, stamp, ownerHistory: owner);
            bridge.PlaceOrUpdate(1, 24f, 24f, 10);
            bridge.SetEntityPosition(0, 24f, 24f);
            Gi.World.Process(owner.World);
            ulong start = Gi.World.LayerHash(owner.World, grid, layer);
            short externalValue = bridge.QueryAt(16f, 16f);
            short trackedValue = bridge.QueryEntity(0);

            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                driver.AddBridge(new GiHostBridge(bridge));
                var lastBridge = new PreparingBridge();
                driver.AddBridge(lastBridge);
                driver.Tick();
                Gi.World.Move(owner.World, external, 32f, 32f);
                bridge.MoveSource(1, 40f, 40f);
                bridge.SetEntityPosition(0, 40f, 40f);
                driver.Tick();
                ulong changed = Gi.World.LayerHash(owner.World, grid, layer);
                ulong sv = loop.Digest();
                ulong state = bond.StateHash();
                Assert.NotEqual(start, changed);

                owner.RefusePreparation = true;
                Assert.False(driver.TryGoBack(0, out _));
                Assert.Equal("gi", driver.RefusedBy);
                Assert.Equal(2L, loop.World.Frame);
                Assert.Equal(2u, bond.NextFrame);
                Assert.Equal(sv, loop.Digest());
                Assert.Equal(state, bond.StateHash());
                Assert.Equal(changed, Gi.World.LayerHash(owner.World, grid, layer));

                owner.RefusePreparation = false;
                lastBridge.Refuse = true;
                Assert.False(driver.TryGoBack(0, out _));
                Assert.Equal(lastBridge.Name, driver.RefusedBy);
                Assert.Equal(2L, loop.World.Frame);
                Assert.Equal(2u, bond.NextFrame);
                Assert.Equal(changed, Gi.World.LayerHash(owner.World, grid, layer));

                lastBridge.Refuse = false;
                Assert.True(driver.TryGoBack(0, out uint at), driver.RefusedBy);
                Assert.Equal(0u, at);
                Assert.Equal(owner.World, bridge.WorldId);
                Assert.Equal(start, Gi.World.LayerHash(owner.World, grid, layer));
                Assert.Equal(externalValue, bridge.QueryAt(16f, 16f));
                Assert.Equal(trackedValue, bridge.QueryEntity(0));
                bridge.MoveSource(1, 40f, 40f);
                Gi.World.Move(owner.World, external, 32f, 32f);
                driver.Tick();
                Assert.Equal(changed, Gi.World.LayerHash(owner.World, grid, layer));
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void LegoPlayMotionPlaysTheSelectedClip()
        {
            using var tables = new BondGeneratedTables();
            var names = default(GeneratedRuleNames);
            Assert.True(names.Find(NameKind.Verb, Encoding.UTF8.GetBytes("play_motion"), out uint verb));
            var bond = BondLoop.Create(BondConfig.Default, tables.Tables);
            try
            {
                var motion = new SaBridgeState(new[] { 1f, 2f }, trackedEntities: 1);
                var (_, pack) = TestArenaHelper.LoadLegoPack();
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, SaMotionBridge>(bond, loop, new SaMotionBridge(motion), sa: motion);
                int slot = loop.Spawn(0);
                Assert.Equal(0, slot);
                var command = new BondCommand { Verb = (ushort)verb, Who = Who.MyTarget, Presence = Has.Amount, Amount = 1 };
                var ctx = BondContext.Empty(0);
                ctx.Target = (uint)slot;
                Assert.Equal(Verdict.Accepted, bond.Admit(ref command, ref ctx, 0, 10000, 0).Verdict);
                BondOp* ops = stackalloc BondOp[2];
                Assert.Equal(2, bond.CopyInputFrame(0, ops, 2));
                int play = ops[0].Kind == (OpKind)BondPorts.SaPlayClip ? 0 : 1;
                Assert.Equal((OpKind)BondPorts.SaPlayClip, ops[play].Kind);
                Assert.Equal(OpKind.GrantOpen, ops[1 - play].Kind);
                Assert.Equal((ushort)1, ops[play].A);
                session.Tick();

                Assert.True(motion.IsPlaying(slot, 1));
                Assert.False(motion.IsPlaying(slot, 0));
                Assert.Equal((1f / 60f) / 2f, motion.NormalizedTime(slot, 1));
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void HighSaClipEdgesAndRewindUseTheFullCatalog()
        {
            var durations = new float[66];
            Array.Fill(durations, 1f);
            var motion = new SaBridgeState(durations, trackedEntities: 1);
            var bridge = new SaMotionBridge(motion);
            var edges = new List<Edge>(4);
            var play = new BondOp { Kind = (OpKind)BondPorts.SaPlayClip, A = 64 };
            bridge.Handle(ref play, 0);
            motion.CaptureSnapshot(0);
            motion.Step(0.25f, edges);
            Assert.Equal(0.25f, motion.NormalizedTime(0, 64));
            Assert.Collection(edges, edge => AssertClipEdge(edge, EdgeKind.ClipStart));

            motion.CaptureSnapshot(1);
            edges.Clear();
            var stop = new BondOp { Kind = (OpKind)BondPorts.SaStop, A = 64 };
            bridge.Handle(ref stop, 0);
            motion.Step(0.25f, edges);
            Assert.Collection(edges, edge => AssertClipEdge(edge, EdgeKind.ClipEnd));

            Assert.True(motion.RestoreSnapshot(1));
            edges.Clear();
            motion.Step(0.25f, edges);
            Assert.Empty(edges);
            Assert.Equal(0.5f, motion.NormalizedTime(0, 64));
            Assert.True(motion.RestoreSnapshot(0));
            motion.Step(0.25f, edges);
            Assert.Collection(edges, edge => AssertClipEdge(edge, EdgeKind.ClipStart));
        }

        static void AssertClipEdge(Edge edge, EdgeKind kind)
        {
            Assert.Equal(kind, edge.Kind);
            Assert.Equal((ushort)64, edge.Id);
            Assert.Equal(0u, edge.Slot);
        }
    }
}
