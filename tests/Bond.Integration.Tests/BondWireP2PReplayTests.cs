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
    public unsafe class BondWireP2PReplayTests
    {
        [Fact]
        public void OutOfOrderWirePacketsRewindAndConvergeBitIdenticallyWithZeroWarmAlloc()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;

            var bondA = BondLoop.Create(bondCfg, live.Tables);
            var bondB = BondLoop.Create(bondCfg, live.Tables);

            try
            {
                using var loopA = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                using var loopB = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });

                using var sessionA = new BondSession<HostKernels, NoHostOpHandler>(
                    bondA, loopA, default, packHash: live.Output.PackHash);
                using var sessionB = new BondSession<HostKernels, NoHostOpHandler>(
                    bondB, loopB, default, packHash: live.Output.PackHash);

                int a0 = loopA.Spawn(0);
                int a1 = loopA.Spawn(0);
                int b0 = loopB.Spawn(0);
                int b1 = loopB.Spawn(0);
                Assert.Equal(a0, b0);
                Assert.Equal(a1, b1);

                ushort hitVerb = (ushort)live.VerbIndex("hit");
                ushort healVerb = (ushort)live.VerbIndex("heal");
                ushort boostVerb = (ushort)live.VerbIndex("boost_power");

                byte[] pktFrame2 = new byte[4096];
                byte[] pktFrame5 = new byte[4096];
                byte[] pktFrame4FromB = new byte[4096];

                // Step both to frame 2
                sessionA.Tick();
                sessionA.Tick();
                sessionB.Tick();
                sessionB.Tick();

                // Machine A admits hit at frame 2 and boost_power at frame 5 (issuer 0)
                var ctxA = BondContext.Empty(2);
                ctxA.Speaker = (uint)a0;
                ctxA.Target = (uint)a1;
                var cmdA2 = new BondCommand { Verb = hitVerb, Who = Who.MyTarget, Presence = Has.Amount, Amount = 40 };
                Assert.Equal(Verdict.Accepted, bondA.Admit(ref cmdA2, ref ctxA, 0, 10000, 2).Verdict);
                int len2 = sessionA.ExportFramePacket(2, pktFrame2, out int ops2);
                Assert.True(len2 > 0 && ops2 == 1);

                while (bondA.NextFrame < 5)
                    sessionA.Tick();

                ctxA.SubmitFrame = 5;
                var cmdA5 = new BondCommand { Verb = boostVerb, Who = Who.MyTarget, Presence = Has.Amount | Has.Frames, Amount = 15, Frames = 5 };
                Assert.Equal(Verdict.Accepted, bondA.Admit(ref cmdA5, ref ctxA, 0, 10000, 5).Verdict);
                int len5 = sessionA.ExportFramePacket(5, pktFrame5, out int ops5);
                Assert.True(len5 > 0 && ops5 == 2);

                while (bondA.NextFrame < 8)
                    sessionA.Tick();

                // Machine B runs independently to frame 8 while admitting its own command at frame 4 (issuer 1)
                while (bondB.NextFrame < 4)
                    sessionB.Tick();

                var ctxB = BondContext.Empty(4);
                ctxB.Speaker = (uint)b0;
                ctxB.Target = (uint)b1;
                var cmdB4 = new BondCommand { Verb = healVerb, Who = Who.MyTarget, Presence = Has.Amount, Amount = 12 };
                Assert.Equal(Verdict.Accepted, bondB.Admit(ref cmdB4, ref ctxB, 1, 10000, 4).Verdict);
                int lenB4 = sessionB.ExportFramePacket(4, pktFrame4FromB, out int opsB4);
                Assert.True(lenB4 > 0 && opsB4 == 1);

                while (bondB.NextFrame < 8)
                    sessionB.Tick();

                // Out-of-order delivery: B receives frame 5 BEFORE frame 2!
                Assert.True(sessionB.ImportFramePacket(pktFrame5.AsSpan(0, len5), out uint f5), $"Import pkt5 failed at B.NextFrame={bondB.NextFrame}");
                Assert.Equal(5u, f5);
                Assert.True(sessionB.ImportFramePacket(pktFrame2.AsSpan(0, len2), out uint f2), $"Import pkt2 failed at B.NextFrame={bondB.NextFrame}");
                Assert.Equal(2u, f2);

                // A receives B's frame 4 packet late
                Assert.True(sessionA.ImportFramePacket(pktFrame4FromB.AsSpan(0, lenB4), out uint f4), $"Import pkt4 failed at A.NextFrame={bondA.NextFrame}");
                Assert.Equal(4u, f4);

                while (bondA.NextFrame < 12) sessionA.Tick();
                while (bondB.NextFrame < 12) sessionB.Tick();

                Assert.Equal(bondA.StateHash(), bondB.StateHash());
                Assert.Equal(loopA.LastDigest, loopB.LastDigest);
                Assert.Equal(loopA.Read(a1, (int)Intrinsic.Health), loopB.Read(b1, (int)Intrinsic.Health));
                Assert.Equal(loopA.Read(a1, (int)Stat.Power), loopB.Read(b1, (int)Stat.Power));

                // Warm zero-allocation check for BondWire WriteFrame + ReadFrame
                Span<byte> wireBuf = stackalloc byte[4096];
                Span<BondOp> opBuf = stackalloc BondOp[64];
                BondWire.WriteFrame(bondA, 2, live.Output.PackHash, wireBuf, out _);
                BondWire.ReadFrame(wireBuf.Slice(0, len2), out _, out _, out _, opBuf, out _);

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int iter = 0; iter < 500; iter++)
                {
                    int bytes = BondWire.WriteFrame(bondA, 2, live.Output.PackHash, wireBuf, out _);
                    bool ok = BondWire.ReadFrame(wireBuf.Slice(0, bytes), out _, out _, out _, opBuf, out _);
                    if (!ok) throw new InvalidOperationException("Wire roundtrip failed.");
                }
                long after = GC.GetAllocatedBytesForCurrentThread();
                Assert.Equal(0L, after - before);
            }
            finally
            {
                bondA.Dispose();
                bondB.Dispose();
            }
        }
    }
}
