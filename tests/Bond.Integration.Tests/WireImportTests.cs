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

        static int AdmittedHitPacket(LiveBondTables live, int hero, int other, byte[] packet)
        {
            var sender = BondLoop.Create(Config(), live.Tables);
            try
            {
                var ctx = BondContext.Empty(2);
                ctx.Speaker = (uint)hero;
                ctx.Target = (uint)hero;
                var hit = new BondCommand { Verb = (ushort)live.VerbIndex("hit"), Who = Who.MyTarget, Presence = Has.Amount, Amount = 5 };
                var first = sender.Admit(ref hit, ref ctx, 1, 10000, 2);
                Assert.Equal(Verdict.Accepted, first.Verdict);
                Assert.Equal(2u, first.Frame);
                ctx.Target = (uint)other;
                var second = sender.Admit(ref hit, ref ctx, 1, 10000, 2);
                Assert.Equal(Verdict.Accepted, second.Verdict);
                Assert.Equal(2u, second.Frame);
                int length = BondWire.WriteFrame(sender, 2, live.Output.PackHash, packet, out int count);
                Assert.Equal(2, count);
                Assert.Equal(BondWire.ByteSize(count), length);
                return length;
            }
            finally
            {
                sender.Dispose();
            }
        }

        [Theory]
        [InlineData(false, 3u)]
        [InlineData(false, 6u)]
        [InlineData(true, 3u)]
        [InlineData(true, 6u)]
        public void AFramePacketWithConflictingHeaderAndOpFramesIsNotApplied(bool changeSecondOp, uint changedFrame)
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
            var bond = BondLoop.Create(Config(), live.Tables);
            var control = BondLoop.Create(Config(), live.Tables);
            try
            {
                var options = new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 };
                using var loop = new FrameLoop<HostKernels>(pack, options);
                using var controlLoop = new FrameLoop<HostKernels>(pack, options);
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: live.Output.PackHash);
                using var controlSession = new BondSession<HostKernels, NoHostOpHandler>(control, controlLoop, default, packHash: live.Output.PackHash);
                int hero = loop.Spawn(0), other = loop.Spawn(0);
                Assert.Equal(hero, controlLoop.Spawn(0));
                Assert.Equal(other, controlLoop.Spawn(0));
                while (bond.NextFrame < 4)
                {
                    session.Tick();
                    controlSession.Tick();
                }

                byte[] packet = new byte[4096];
                int length = AdmittedHitPacket(live, hero, other, packet);
                Span<BondOp> decoded = stackalloc BondOp[2];
                Assert.Equal(BondWireReadResult.Ok, BondWire.DecodeFrame(packet.AsSpan(0, length), out uint validFrame, out _, out _, decoded, out int validCount));
                Assert.Equal(2u, validFrame);
                Assert.Equal(2, validCount);
                Assert.Equal(2u, decoded[0].Frame);
                Assert.Equal(2u, decoded[1].Frame);
                Assert.NotEqual(decoded[0].Seq, decoded[1].Seq);

                int heroBefore = loop.Read(hero, (int)Intrinsic.Health);
                int otherBefore = loop.Read(other, (int)Intrinsic.Health);
                Assert.Equal(heroBefore, controlLoop.Read(hero, (int)Intrinsic.Health));
                Assert.Equal(otherBefore, controlLoop.Read(other, (int)Intrinsic.Health));
                Assert.True(controlSession.ImportFramePacket(packet.AsSpan(0, length), out uint imported));
                Assert.Equal(2u, imported);
                Assert.Equal(2, control.Input.Used);
                Assert.Equal(heroBefore - 5, controlLoop.Read(hero, (int)Intrinsic.Health));
                Assert.Equal(otherBefore - 5, controlLoop.Read(other, (int)Intrinsic.Health));
                ulong controlDigest = controlLoop.World.Digest();
                Assert.True(controlSession.ImportFramePacket(packet.AsSpan(0, length), out imported));
                Assert.Equal(2u, imported);
                Assert.Equal(2, control.Input.Used);
                Assert.Equal(controlDigest, controlLoop.World.Digest());

                byte[] bad = (byte[])packet.Clone();
                int offset = changeSecondOp ? BondWire.HeaderBytes + sizeof(BondOp) : 4;
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(offset, 4), changedFrame);
                var decode = BondWire.DecodeFrame(bad.AsSpan(0, length), out uint badFrame, out _, out _, decoded, out int badCount);
                int usedBefore = bond.Input.Used;
                ulong bondBefore = bond.StateHash(), digestBefore = loop.World.Digest();
                ulong frame2Before = bond.Input.FrameHash(2), changedBefore = bond.Input.FrameHash(changedFrame);
                bool took = session.ImportFramePacket(bad.AsSpan(0, length), out uint reportedFrame);

                Assert.Equal((BondWireReadResult.InvalidPacket, 0u, 0, false, 0u, 4u, 4L, usedBefore,
                        bondBefore, digestBefore, frame2Before, changedBefore, heroBefore, otherBefore),
                    (decode, badFrame, badCount, took, reportedFrame, bond.NextFrame, loop.World.Frame, bond.Input.Used,
                        bond.StateHash(), loop.World.Digest(), bond.Input.FrameHash(2), bond.Input.FrameHash(changedFrame),
                        loop.Read(hero, (int)Intrinsic.Health), loop.Read(other, (int)Intrinsic.Health)));

                Assert.True(session.ImportFramePacket(packet.AsSpan(0, length), out reportedFrame));
                Assert.Equal(2u, reportedFrame);
                Assert.Equal(control.Input.FrameHash(2), bond.Input.FrameHash(2));
                Assert.Equal(control.StateHash(), bond.StateHash());
                Assert.Equal(controlDigest, loop.World.Digest());
                Assert.True(session.ImportFramePacket(packet.AsSpan(0, length), out reportedFrame));
                Assert.Equal(2, bond.Input.Used);
                Assert.Equal(controlDigest, loop.World.Digest());
            }
            finally
            {
                control.Dispose();
                bond.Dispose();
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
