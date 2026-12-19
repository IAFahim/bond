using System;
using Bond;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public unsafe sealed class WireImportTests
    {
        static BondConfig Config()
        {
            BondConfig config = BondConfig.Default;
            config.InputDelay = 0;
            config.Window = 256;
            config.KeepBack = 64;
            return config;
        }

        static int Packet(LiveBondTables live, BondOp[] ops, byte[] packet)
        {
            var sender = BondLoop.Create(Config(), live.Tables);
            try
            {
                for (int i = 0; i < ops.Length; i++)
                {
                    BondOp op = ops[i];
                    Assert.Equal(JournalAdd.Ok, sender.AddRemote(&op, 1));
                }
                return BondWire.WriteFrame(sender, ops[0].Frame, live.Output.PackHash, packet, out _);
            }
            finally
            {
                sender.Dispose();
            }
        }

        [Theory]
        [InlineData(OpKind.StatAdd, 0u)]
        [InlineData(OpKind.StatAdd, 0x80000000u)]
        [InlineData(OpKind.StatRemoveSource, 0u)]
        [InlineData(OpKind.StatRemoveSource, 0xFFFFFFFFu)]
        public void APacketWithAStatOpSvCannotTakeIsRefusedWholeAndTheSessionKeepsRunning(OpKind kind, uint grant)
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

                var good = new BondOp { Frame = 2, Seq = 1, Issuer = 1, Kind = OpKind.Send, Target = (uint)unit, Source = BondIds.NoSlot, Amount = 5, A = 0x0101 };
                var bad = new BondOp { Frame = 2, Seq = 2, Issuer = 1, Kind = kind, Target = (uint)unit, Amount = 5, A = 1, Grant = grant };
                byte[] packet = new byte[4096];
                int length = Packet(live, new[] { good, bad }, packet);
                Assert.True(length > 0);
                ulong state = bond.StateHash();
                ulong digest = loop.LastDigest;

                Assert.False(session.ImportFramePacket(packet.AsSpan(0, length), out _));
                Assert.Equal(4u, bond.NextFrame);
                Assert.Equal(state, bond.StateHash());
                Assert.Equal(digest, loop.LastDigest);

                while (bond.NextFrame < 8)
                    session.Tick();
                Assert.True(session.Rewind(6), session.RefusedBy);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void APacketOfStatOpsWithBondGrantIdsIsTaken()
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
                var add = new BondOp { Frame = 2, Seq = 1, Issuer = 1, Kind = OpKind.StatAdd, Target = (uint)unit, Amount = 5, A = 1, Grant = SvBondSource.GrantMask };
                byte[] packet = new byte[4096];
                int length = Packet(live, new[] { add }, packet);
                Assert.True(session.ImportFramePacket(packet.AsSpan(0, length), out uint frame));
                Assert.Equal(2u, frame);
                Assert.Equal(4u, bond.NextFrame);
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
