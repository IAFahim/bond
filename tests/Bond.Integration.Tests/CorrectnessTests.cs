using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Lego;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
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
                BondOp op = default;
                Assert.Equal(1, bond.CopyInputFrame(0, &op, 1));
                Assert.Equal((ushort)1, op.A);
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
