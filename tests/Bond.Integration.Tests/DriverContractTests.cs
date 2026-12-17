using System;
using System.Collections.Generic;
using Bond;
using Bond.Author;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(GiWorldsCollection.Name)]
    public unsafe class DriverContractTests
    {
        static BondConfig LockstepConfig()
        {
            BondConfig config = BondConfig.Default;
            config.Window = 256;
            config.KeepBack = 64;
            config.InputDelay = 0;
            return config;
        }

        static byte[] HitPacket(LiveBondTables live, HostPack pack, uint frame, out int length)
        {
            var sender = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(sender, loop, default, packHash: live.Output.PackHash);
                int hero = loop.Spawn(0);
                int foe = loop.Spawn(0);
                while (sender.NextFrame < frame)
                    session.Tick();
                var ctx = BondContext.Empty(frame);
                ctx.Speaker = (uint)hero;
                ctx.Target = (uint)foe;
                var hit = new BondCommand { Verb = (ushort)live.VerbIndex("hit"), Who = Who.MyTarget, Presence = Has.Amount, Amount = 40 };
                Assert.Equal(Verdict.Accepted, sender.Admit(ref hit, ref ctx, 1, 10000, frame).Verdict);
                byte[] packet = new byte[4096];
                length = session.ExportFramePacket(frame, packet, out _);
                Assert.True(length > 0);
                return packet;
            }
            finally
            {
                sender.Dispose();
            }
        }

        [Fact]
        public void APacketForTheFrameThatJustRanIsAppliedLikeOneOnTime()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            byte[] packet = HitPacket(live, pack, 2, out int length);
            var onTime = BondLoop.Create(LockstepConfig(), live.Tables);
            var late = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var onTimeLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var lateLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var onTimeSession = new BondSession<HostKernels, NoHostOpHandler>(onTime, onTimeLoop, default, packHash: live.Output.PackHash);
                using var lateSession = new BondSession<HostKernels, NoHostOpHandler>(late, lateLoop, default, packHash: live.Output.PackHash);
                foreach (var loop in new[] { onTimeLoop, lateLoop })
                {
                    loop.Spawn(0);
                    loop.Spawn(0);
                }

                while (onTime.NextFrame < 2)
                    onTimeSession.Tick();
                Assert.True(onTimeSession.ImportFramePacket(packet.AsSpan(0, length), out _));
                while (late.NextFrame < 3)
                    lateSession.Tick();
                Assert.True(lateSession.ImportFramePacket(packet.AsSpan(0, length), out _));

                while (onTime.NextFrame < 12)
                {
                    onTimeSession.Tick();
                    if (late.NextFrame < onTime.NextFrame)
                        lateSession.Tick();
                }
                Assert.Equal(onTime.StateHash(), late.StateHash());
                Assert.Equal(onTimeLoop.LastDigest, lateLoop.LastDigest);

                int used = late.Input.Used;
                ulong svBefore = lateLoop.LastDigest;
                Assert.True(lateSession.ImportFramePacket(packet.AsSpan(0, length), out _), "a packet sent twice is a duplicate, not an error");
                Assert.Equal(used, late.Input.Used);
                Assert.Equal(12u, late.NextFrame);
                Assert.Equal(svBefore, lateLoop.LastDigest);
            }
            finally
            {
                onTime.Dispose();
                late.Dispose();
            }
        }

        [Fact]
        public void APacketARewindCannotReachIsRefusedEveryTimeAndLeavesNothing()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            byte[] packet = HitPacket(live, pack, 2, out int length);
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                var motion = new SaBridgeState(new[] { 1.0f, 0.5f }, trackedEntities: 8, snapshotWindow: 8);
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, sa: motion, packHash: live.Output.PackHash);
                loop.Spawn(0);
                loop.Spawn(0);
                while (bond.NextFrame < 30)
                    session.Tick();
                ulong before = bond.StateHash();
                int used = bond.Input.Used;

                Assert.False(session.ImportFramePacket(packet.AsSpan(0, length), out _), "the motion snapshots reach back 8 frames, frame 2 is 28 back");
                Assert.Equal(used, bond.Input.Used);
                Assert.False(session.ImportFramePacket(packet.AsSpan(0, length), out _), "the retry is refused too, not taken for a duplicate");
                Assert.Equal(used, bond.Input.Used);
                Assert.Equal(before, bond.StateHash());
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void ARewindReachesTheFirstSnapshotOfASessionThatJoinedARunningWorld()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 2 });
                loop.Spawn(0);
                using (var first = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash))
                    while (bond.NextFrame < 10)
                        first.Tick();
                Assert.Equal(10L, loop.World.Journal.BeginOf(loop.World.EpochAtOrBefore(10)));

                var motion = new SaBridgeState(new[] { 1.0f, 0.5f }, trackedEntities: 8, snapshotWindow: 64);
                using var joined = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, sa: motion, packHash: live.Output.PackHash);
                while (bond.NextFrame < 14)
                    joined.Tick();
                ulong bondBefore = bond.StateHash();
                ulong svBefore = loop.LastDigest;

                Assert.True(joined.Rewind(10), "frame 10 is the first motion snapshot and the start of sv's epoch: " + joined.RefusedBy);
                while (bond.NextFrame < 14)
                    joined.Tick();
                Assert.Equal(bondBefore, bond.StateHash());
                Assert.Equal(svBefore, loop.LastDigest);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void AnImportBetweenApplyAndObserveIsRefusedAndTheClocksStayTogether()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            byte[] packet = HitPacket(live, pack, 4, out int length);
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                loop.Spawn(0);
                loop.Spawn(0);
                while (bond.NextFrame < 4)
                    session.Tick();
                long gap = loop.World.Frame - bond.NextFrame;
                int used = bond.Input.Used;

                session.ApplyNext();
                Assert.False(session.ImportFramePacket(packet.AsSpan(0, length), out _), "frame 4 is applied but sv has not stepped it");
                Assert.Equal("the frame in progress", session.RefusedBy);
                Assert.Equal(used, bond.Input.Used);
                loop.Step();
                session.ObserveLast();
                Assert.Equal(gap, loop.World.Frame - bond.NextFrame);

                Assert.True(session.ImportFramePacket(packet.AsSpan(0, length), out _), "once the frame is observed the packet replays");
                Assert.Equal(gap, loop.World.Frame - bond.NextFrame);
                Assert.Equal(5u, bond.NextFrame);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void APacketWithACommandLongerThanAPeerCanSayAddsNothing()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var sender = BondLoop.Create(LockstepConfig(), live.Tables);
            var receiver = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var senderLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var receiverLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var senderSession = new BondSession<HostKernels, NoHostOpHandler>(sender, senderLoop, default, packHash: live.Output.PackHash);
                using var receiverSession = new BondSession<HostKernels, NoHostOpHandler>(receiver, receiverLoop, default, packHash: live.Output.PackHash);
                const int Long = BondIds.MaxOpsPerCommand + 1;
                BondOp* ops = stackalloc BondOp[Long];
                for (int i = 0; i < Long; i++)
                    ops[i] = new BondOp { Frame = 2, Issuer = 1, Seq = 7, Kind = OpKind.Send, Target = (uint)i, Amount = 1 };
                Assert.Equal(JournalAdd.Ok, sender.Input.AddCommand(ops, Long, null));
                byte[] packet = new byte[16384];
                int length = senderSession.ExportFramePacket(2, packet, out int opCount);
                Assert.Equal(Long, opCount);

                Assert.False(receiverSession.ImportFramePacket(packet.AsSpan(0, length), out _));
                Assert.Equal(0, receiver.Input.Used);
            }
            finally
            {
                sender.Dispose();
                receiver.Dispose();
            }
        }

        [Fact]
        public void ARetransmittedPacketIsADuplicateEvenWhenTheJournalIsFull()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            byte[] packet = HitPacket(live, pack, 2, out int length);
            BondConfig tight = LockstepConfig();
            tight.JournalOps = 1;
            var bond = BondLoop.Create(tight, live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                loop.Spawn(0);
                loop.Spawn(0);
                while (bond.NextFrame < 2)
                    session.Tick();
                Assert.True(session.ImportFramePacket(packet.AsSpan(0, length), out _));
                Assert.Equal(bond.Input.Capacity, bond.Input.Used);
                Assert.True(session.ImportFramePacket(packet.AsSpan(0, length), out _), "the same packet again adds nothing, so it fits");
                Assert.Equal(bond.Input.Capacity, bond.Input.Used);
            }
            finally
            {
                bond.Dispose();
            }
        }

        struct IgnoreOps : IOpVisitor
        {
            public void Visit(ref BondOp op) { }
        }

        [Fact]
        public void TakingBackAnOverweightCommandLeavesTheFrameBudgetWhole()
        {
            Journal journal = Journal.Create(16, 16, 4, 100);
            try
            {
                BondOp* ops = stackalloc BondOp[2];
                int* weights = stackalloc int[2];
                for (int i = 0; i < 2; i++)
                {
                    ops[i] = new BondOp { Frame = 3, Issuer = 1, Seq = 1, Kind = OpKind.Send };
                    weights[i] = int.MaxValue;
                }
                Assert.Equal(JournalAdd.Ok, journal.AddCommand(ops, 2, weights, false));
                Assert.Equal(int.MaxValue, journal.WeightAt(3));
                var ignore = new IgnoreOps();
                Assert.True(journal.RemoveCommand(3, 1, 1, ref ignore));
                Assert.Equal(0, journal.WeightAt(3));

                ops[0].Seq = 2;
                weights[0] = 101;
                Assert.Equal(JournalAdd.FrameFull, journal.AddCommand(ops, 1, weights));
                weights[0] = 100;
                Assert.Equal(JournalAdd.Ok, journal.AddCommand(ops, 1, weights));
            }
            finally
            {
                journal.Dispose();
            }
        }

        sealed class RewindingBridge : IHostBridge
        {
            public BondDriver<HostKernels, NoHostOpHandler> Driver;
            public uint RewindAt;
            public int Tried;
            public int Went;
            public string Name => "rewinds from inside the frame";
            public void Handle(ref BondOp op, uint target) { }
            public void CaptureSnapshot(uint frame) => TryBack(frame);
            public void Step(uint frame, float deltaTime, List<Edge> outEdges) => TryBack(frame);
            public bool RestoreSnapshot(uint frame) => true;
            public bool CanRestore(uint frame) => true;
            public void Dispose() { }

            void TryBack(uint frame)
            {
                if (frame < RewindAt) return;
                Tried++;
                if (Driver.TryGoBack(frame - 2, out _)) Went++;
            }
        }

        [Fact]
        public void ABridgeCannotRewindFromInsideTheFrame()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                var bridge = new RewindingBridge { Driver = driver, RewindAt = 4 };
                driver.AddBridge(bridge);
                loop.Spawn(0);
                while (bond.NextFrame < 4)
                    driver.Tick();
                long gap = loop.World.Frame - bond.NextFrame;

                driver.Tick();
                Assert.Equal(2, bridge.Tried);
                Assert.Equal(0, bridge.Went);
                Assert.Equal("the frame in progress", driver.RefusedBy);
                Assert.Equal(FrameResult.Ok, driver.LastApply);
                Assert.Equal(FrameResult.Ok, driver.LastObserve);
                Assert.Equal(gap, loop.World.Frame - bond.NextFrame);

                bridge.RewindAt = uint.MaxValue;
                Assert.True(driver.TryGoBack(3, out _), "after the frame a rewind works: " + driver.RefusedBy);
            }
            finally
            {
                bond.Dispose();
            }
        }

        sealed class ClearingBridge : IHostBridge
        {
            public string Name => "clears its output";
            public void Handle(ref BondOp op, uint target) { }
            public void CaptureSnapshot(uint frame) { }
            public void Step(uint frame, float deltaTime, List<Edge> outEdges) => outEdges.Clear();
            public bool RestoreSnapshot(uint frame) => true;
            public bool CanRestore(uint frame) => true;
            public void Dispose() { }
        }

        [Fact]
        public void ABridgeThatClearsItsOutputCannotEraseTheFramesEdges()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop);
                driver.AddBridge(new ClearingBridge());
                int hero = loop.Spawn(0);
                RuleDraft onPress = default;
                Assert.Equal(RuleReason.None, onPress.When(EdgeKind.Input, 0));
                Assert.Equal(RuleReason.None, onPress.Then((ushort)live.VerbIndex("boost_power"), 7, 20, EffectTo.Self));
                Assert.Equal(RuleReason.None, onPress.Build(ref live.Tables, out RuleSet pressRule));
                int pressId = bond.DefineReactor(ref pressRule.On);
                var ctx = BondContext.Empty(0);
                ctx.Speaker = (uint)hero;
                var arm = new BondCommand { Verb = (ushort)live.VerbIndex("arm_reactor"), Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)pressId };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref ctx, 0, 10000, 0).Verdict);
                driver.Tick();

                long firesBefore = bond.Stats.Fires;
                for (uint unit = 0; unit < 10; unit++)
                    driver.InjectInput(0, unit);
                driver.Tick();
                Assert.Equal(10, bond.Stats.Fires - firesBefore);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void ACallerOwnedGiStateKeepsItsOldConstructorAndAZeroSourceCapacity()
        {
            var gi = new GiBridgeState(0, 0, 0, 0, maxSources: 0);
            gi.PlaceOrUpdate(1, 1f, 1f, 10);
            Assert.Equal(0, gi.MaxSources);
            Assert.Equal(-1, gi.FindSourceIndex(1));
        }

        [Fact]
        public void SessionTimesIsAFieldThatKeepsCounting()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                session.Times.Frames = 5;
                session.Tick();
                Assert.Equal(6, session.Times.Frames);
                Assert.True(session.Times.SvStep > 0);
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
