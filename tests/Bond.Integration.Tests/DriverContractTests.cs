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

        sealed class ClearingBridge : IHostBridge
        {
            public string Name => "clears its output";
            public void Handle(ref BondOp op, uint target) { }
            public void CaptureSnapshot(uint frame) { }
            public void Step(uint frame, float deltaTime, List<Edge> outEdges) => outEdges.Clear();
            public bool RestoreSnapshot(uint frame) => true;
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
