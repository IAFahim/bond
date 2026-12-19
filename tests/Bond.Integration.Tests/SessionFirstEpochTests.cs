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
