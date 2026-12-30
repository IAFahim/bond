using Bond;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public sealed class SessionFirstEpochTests
    {
        static BondConfig Config()
        {
            BondConfig config = BondConfig.Default;
            config.InputDelay = 0;
            return config;
        }

        [Theory]
        [InlineData(0u)]
        [InlineData(1u)]
        public void ARewindIntoTheEpochThatHoldsTheHostsOwnSpawnIsRefusedAndChangesNothing(uint target)
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(Config(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                int unit = loop.Spawn(0);
                while (bond.NextFrame < 6)
                    session.Tick();
                ulong digest = loop.LastDigest;
                ulong bondHash = bond.StateHash();
                int health = loop.Read(unit, (int)Intrinsic.Health);
                Assert.NotEqual(0, health);

                Assert.False(session.Rewind(target));
                Assert.Equal(0L, session.HostChangedAt);
                Assert.NotNull(session.RefusedBy);
                Assert.Equal(6u, bond.NextFrame);
                Assert.Equal(6L, loop.World.Frame);
                Assert.Equal(digest, loop.LastDigest);
                Assert.Equal(bondHash, bond.StateHash());
                Assert.Equal(health, loop.Read(unit, (int)Intrinsic.Health));

                while (bond.NextFrame < 10)
                    session.Tick();
                Assert.Equal(health, loop.Read(unit, (int)Intrinsic.Health));
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void ARewindPastTheHostsOwnSpawnStillReplaysExactly()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(Config(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                int unit = loop.Spawn(0);
                while (bond.NextFrame < 4)
                    session.Tick();
                int late = loop.Spawn(0);
                while (bond.NextFrame < 9)
                    session.Tick();
                ulong digest = loop.LastDigest;
                int health = loop.Read(late, (int)Intrinsic.Health);
                Assert.NotEqual(0, health);
                Assert.Equal(4L, session.HostChangedAt);

                Assert.False(session.Rewind(4));
                Assert.Equal(9u, bond.NextFrame);
                Assert.True(session.Rewind(6));
                while (bond.NextFrame < 9)
                    session.Tick();
                Assert.Equal(digest, loop.LastDigest);
                Assert.Equal(health, loop.Read(late, (int)Intrinsic.Health));
                Assert.NotEqual(0, loop.Read(unit, (int)Intrinsic.Health));
            }
            finally
            {
                bond.Dispose();
            }
        }

        static byte[] EarlierHitPacket(LiveBondTables live, HostPack pack, out int length)
        {
            var sender = BondLoop.Create(Config(), live.Tables);
            try
            {
                using var senderLoop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var senderSession = new BondSession<HostKernels, NoHostOpHandler>(sender, senderLoop, default, packHash: live.Output.PackHash);
                int target = senderLoop.Spawn(0);
                int speaker = senderLoop.Spawn(0);
                while (sender.NextFrame < 4)
                    senderSession.Tick();
                var ctx = BondContext.Empty(4);
                ctx.Speaker = (uint)speaker;
                ctx.Target = (uint)target;
                var hit = new BondCommand { Verb = (ushort)live.VerbIndex("hit"), Who = Who.MyTarget, Presence = Has.Amount, Amount = 10 };
                Assert.Equal(Verdict.Accepted, sender.Admit(ref hit, ref ctx, 1, 10000, 4).Verdict);
                var packet = new byte[4096];
                length = senderSession.ExportFramePacket(4, packet, out int count);
                Assert.True(length > 0);
                Assert.Equal(1, count);
                return packet;
            }
            finally
            {
                sender.Dispose();
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public unsafe void AHostChangeBeforeTheNextTickBlocksRewindWithoutLosingItsState(bool kill, bool latePacket)
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            byte[] packet = EarlierHitPacket(live, pack, out int length);
            var bond = BondLoop.Create(Config(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 2 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                int neighbor = loop.Spawn(0);
                int subject = loop.Spawn(0);
                while (bond.NextFrame < 6)
                    session.Tick();
                Assert.Equal(0L, session.HostChangedAt);
                Assert.Equal(4L, loop.World.Journal.BeginOf(loop.World.EpochAtOrBefore(4)));
                ulong earlier = loop.World.Digest();

                int changed = subject;
                if (kill)
                    Assert.True(loop.Kill(subject));
                else
                    changed = loop.Spawn(0);
                var state = kill ? global::Sv.SlotState.Dying : global::Sv.SlotState.Live;
                Assert.Equal(state, loop.World.StateOf(changed));
                Assert.Equal(global::Sv.SlotState.Live, loop.World.StateOf(neighbor));
                Assert.Equal(6u, bond.NextFrame);
                Assert.Equal(6L, loop.World.Frame);
                loop.Log.Commands(6, out int pendingCommands);
                Assert.Equal(1, pendingCommands);
                ulong digest = loop.World.Digest();
                Assert.NotEqual(earlier, digest);
                ulong bondHash = bond.StateHash();
                int used = bond.Input.Used;
                int neighborHealth = loop.Read(neighbor, (int)Intrinsic.Health);

                Assert.True(session.Rewind(6));
                Assert.Equal(digest, loop.World.Digest());

                bool accepted = latePacket
                    ? session.ImportFramePacket(new System.ReadOnlySpan<byte>(packet, 0, length), out _)
                    : session.Rewind(4);
                loop.Log.Commands(6, out int pendingAfter);
                Assert.Equal((false, 6u, 6L, digest, bondHash, state, 1, used, neighborHealth),
                    (accepted, bond.NextFrame, loop.World.Frame, loop.World.Digest(), bond.StateHash(),
                        loop.World.StateOf(changed), pendingAfter, bond.Input.Used, loop.Read(neighbor, (int)Intrinsic.Health)));
                Assert.Equal("the host's own sv spawns and kills, which Bond cannot replay", session.RefusedBy);
                Assert.Equal(6L, session.HostChangedAt);
                Assert.Equal(global::Sv.SlotState.Live, loop.World.StateOf(neighbor));

                if (latePacket)
                    Assert.False(session.ImportFramePacket(new System.ReadOnlySpan<byte>(packet, 0, length), out _));
                else
                    Assert.False(session.Rewind(4));
                loop.Log.Commands(6, out int retriedPending);
                Assert.Equal((digest, bondHash, state, 1, used),
                    (loop.World.Digest(), bond.StateHash(), loop.World.StateOf(changed), retriedPending, bond.Input.Used));

                while (bond.NextFrame < 10)
                    session.Tick();
                Assert.Equal(!kill, loop.World.StateOf(changed) == global::Sv.SlotState.Live);
                Assert.Equal(6L, session.HostChangedAt);
                ulong afterHost = loop.World.Digest();
                ulong afterBond = bond.StateHash();
                Assert.True(session.Rewind(8), session.RefusedBy);
                while (bond.NextFrame < 10)
                    session.Tick();
                Assert.Equal(afterHost, loop.World.Digest());
                Assert.Equal(afterBond, bond.StateHash());
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void ARewindToTheFirstFrameStillWorksWhenTheHostChangedNothingBeforeTheFirstTick()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(Config(), live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                while (bond.NextFrame < 6)
                    session.Tick();
                ulong digest = loop.LastDigest;
                Assert.Equal(-1L, session.HostChangedAt);
                Assert.True(session.Rewind(0));
                Assert.Equal(0u, bond.NextFrame);
                while (bond.NextFrame < 6)
                    session.Tick();
                Assert.Equal(digest, loop.LastDigest);
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
