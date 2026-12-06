using System;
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
    public unsafe class SessionRewindTests
    {
        static BondConfig LockstepConfig()
        {
            BondConfig config = BondConfig.Default;
            config.Window = 256;
            config.KeepBack = 64;
            config.InputDelay = 0;
            return config;
        }

        static void ArmPressBoostsPower(BondLoop bond, LiveBondTables live, uint speaker)
        {
            RuleDraft onPress = default;
            Assert.Equal(RuleReason.None, onPress.When(EdgeKind.Input, 0));
            Assert.Equal(RuleReason.None, onPress.Then((ushort)live.VerbIndex("boost_power"), 7, 20, EffectTo.Self));
            Assert.Equal(RuleReason.None, onPress.Build(ref live.Tables, out RuleSet pressRule));
            int pressId = bond.DefineReactor(ref pressRule.On);
            Assert.True(pressId >= 0);
            var ctx = BondContext.Empty(0);
            ctx.Speaker = speaker;
            var arm = new BondCommand { Verb = (ushort)live.VerbIndex("arm_reactor"), Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)pressId };
            Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref ctx, 0, 10000, 0).Verdict);
        }

        [Fact]
        public void ALatePacketLeavesAButtonPressedNowOnTheCurrentFrame()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var sender = BondLoop.Create(LockstepConfig(), live.Tables);
            var pressFirst = BondLoop.Create(LockstepConfig(), live.Tables);
            var packetFirst = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var senderLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var pressFirstLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var packetFirstLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var senderSession = new BondSession<HostKernels, NoHostOpHandler>(sender, senderLoop, default, packHash: live.Output.PackHash);
                using var pressFirstSession = new BondSession<HostKernels, NoHostOpHandler>(pressFirst, pressFirstLoop, default, packHash: live.Output.PackHash);
                using var packetFirstSession = new BondSession<HostKernels, NoHostOpHandler>(packetFirst, packetFirstLoop, default, packHash: live.Output.PackHash);
                int hero = 0, foe = 0;
                foreach (var loop in new[] { senderLoop, pressFirstLoop, packetFirstLoop })
                {
                    hero = loop.Spawn(0);
                    foe = loop.Spawn(0);
                }
                ArmPressBoostsPower(pressFirst, live, (uint)hero);
                ArmPressBoostsPower(packetFirst, live, (uint)hero);

                while (sender.NextFrame < 2)
                    senderSession.Tick();
                var hitContext = BondContext.Empty(2);
                hitContext.Speaker = (uint)hero;
                hitContext.Target = (uint)foe;
                var hit = new BondCommand { Verb = (ushort)live.VerbIndex("hit"), Who = Who.MyTarget, Presence = Has.Amount, Amount = 40 };
                Assert.Equal(Verdict.Accepted, sender.Admit(ref hit, ref hitContext, 1, 10000, 2).Verdict);
                byte[] latePacket = new byte[4096];
                int latePacketLength = senderSession.ExportFramePacket(2, latePacket, out _);
                Assert.True(latePacketLength > 0);

                while (pressFirst.NextFrame < 8)
                    pressFirstSession.Tick();
                while (packetFirst.NextFrame < 8)
                    packetFirstSession.Tick();

                pressFirstSession.InjectInputEdge(0, (uint)hero);
                Assert.True(pressFirstSession.ImportFramePacket(latePacket.AsSpan(0, latePacketLength), out _));
                Assert.True(packetFirstSession.ImportFramePacket(latePacket.AsSpan(0, latePacketLength), out _));
                packetFirstSession.InjectInputEdge(0, (uint)hero);
                Assert.Equal(packetFirst.StateHash(), pressFirst.StateHash());

                while (pressFirst.NextFrame < 40)
                {
                    pressFirstSession.Tick();
                    packetFirstSession.Tick();
                    Assert.Equal(packetFirst.StateHash(), pressFirst.StateHash());
                    Assert.Equal(packetFirstLoop.LastDigest, pressFirstLoop.LastDigest);
                }
            }
            finally
            {
                sender.Dispose();
                pressFirst.Dispose();
                packetFirst.Dispose();
            }
        }

        [Fact]
        public void APacketThatDoesNotFitAddsNothing()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            BondConfig small = LockstepConfig();
            small.JournalOps = 2;
            var sender = BondLoop.Create(LockstepConfig(), live.Tables);
            var receiver = BondLoop.Create(small, live.Tables);
            try
            {
                using var senderLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var receiverLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var senderSession = new BondSession<HostKernels, NoHostOpHandler>(sender, senderLoop, default, packHash: live.Output.PackHash);
                using var receiverSession = new BondSession<HostKernels, NoHostOpHandler>(receiver, receiverLoop, default, packHash: live.Output.PackHash);
                int hero = 0, foe = 0;
                foreach (var loop in new[] { senderLoop, receiverLoop })
                {
                    hero = loop.Spawn(0);
                    foe = loop.Spawn(0);
                }
                while (sender.NextFrame < 2)
                    senderSession.Tick();
                for (int i = 0; i < 3; i++)
                {
                    var ctx = BondContext.Empty(2);
                    ctx.Speaker = (uint)hero;
                    ctx.Target = (uint)foe;
                    var hit = new BondCommand { Verb = (ushort)live.VerbIndex("hit"), Who = Who.MyTarget, Presence = Has.Amount, Amount = 10 };
                    Assert.Equal(Verdict.Accepted, sender.Admit(ref hit, ref ctx, 1, 10000, 2).Verdict);
                }
                byte[] packet = new byte[4096];
                int length = senderSession.ExportFramePacket(2, packet, out _);
                while (receiver.NextFrame < 6)
                    receiverSession.Tick();
                ulong before = receiverLoop.LastDigest;

                Assert.False(receiverSession.ImportFramePacket(packet.AsSpan(0, length), out _), "three ops do not fit a journal of two");
                Assert.Equal(0, receiver.Input.Used);
                Assert.Equal(before, receiverLoop.LastDigest);
            }
            finally
            {
                sender.Dispose();
                receiver.Dispose();
            }
        }

        [Fact]
        public void EveryEdgeOfAFrameReachesTheRules()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, maxEdges: 64, packHash: live.Output.PackHash);
                int hero = loop.Spawn(0);
                ArmPressBoostsPower(bond, live, (uint)hero);
                session.Tick();
                long firesBefore = bond.Stats.Fires;
                for (uint unit = 0; unit < 100; unit++)
                    session.InjectInputEdge(0, unit);
                session.Tick();
                Assert.Equal(100, bond.Stats.Fires - firesBefore);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void ARewindDeeperThanAnySnapshotChangesNothing()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var bond = BondLoop.Create(LockstepConfig(), live.Tables);
            try
            {
                var motion = new SaBridgeState(new[] { 1.0f, 0.5f }, trackedEntities: 8, snapshotWindow: 8);
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, sa: motion, packHash: live.Output.PackHash);
                int hero = loop.Spawn(0);
                int foe = loop.Spawn(0);
                var ctx = BondContext.Empty(2);
                ctx.Speaker = (uint)hero;
                ctx.Target = (uint)foe;
                while (bond.NextFrame < 2)
                    session.Tick();
                var hit = new BondCommand { Verb = (ushort)live.VerbIndex("hit"), Who = Who.MyTarget, Presence = Has.Amount, Amount = 40 };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref hit, ref ctx, 0, 10000, 2).Verdict);
                while (bond.NextFrame < 30)
                    session.Tick();
                ulong bondBefore = bond.StateHash();
                ulong svBefore = loop.LastDigest;
                int foeHealthBefore = loop.Read(foe, (int)Intrinsic.Health);

                Assert.False(session.Rewind(10), "the motion snapshots reach back 8 frames, so a rewind of 20 is refused");
                Assert.Equal(30u, bond.NextFrame);
                Assert.Equal(bondBefore, bond.StateHash());
                Assert.Equal(svBefore, loop.LastDigest);
                Assert.Equal(foeHealthBefore, loop.Read(foe, (int)Intrinsic.Health));

                Assert.True(session.Rewind(26), "a rewind inside every window still works");
                while (bond.NextFrame < 30)
                    session.Tick();
                Assert.Equal(bondBefore, bond.StateHash());
                Assert.Equal(svBefore, loop.LastDigest);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void AnInputEveryFrameKeepsOnlyTheFramesARewindCanReach()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            BondConfig config = LockstepConfig();
            var bond = BondLoop.Create(config, live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                int hero = loop.Spawn(0);
                ArmPressBoostsPower(bond, live, (uint)hero);
                while (bond.NextFrame < 2000)
                {
                    session.InjectInputEdge(0, (uint)hero);
                    session.Tick();
                }
                Assert.True(session.InputFramesKept <= config.KeepBack + 64, "the session keeps the inputs of " + session.InputFramesKept + " frames");
                ulong bondBefore = bond.StateHash();
                ulong svBefore = loop.LastDigest;
                Assert.True(session.Rewind(2000 - 40));
                while (bond.NextFrame < 2000)
                    session.Tick();
                Assert.Equal(bondBefore, bond.StateHash());
                Assert.Equal(svBefore, loop.LastDigest);
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
