using System;
using System.Collections.Generic;
using Bond;
using Py;
using Sv.Bond;
using Xunit;
using PyWorld = global::Py.World;

namespace Bond.Integration.Tests
{
    [Collection(AllocationCollection.Name)]
    public unsafe class PyBridgeTests
    {
        const float Half = 0.5f;
        const float Dt = 1f / 60f;

        static BondOp Op(byte kind, int amount, ushort a = 0, bool undo = false)
        {
            return new BondOp { Kind = (OpKind)kind, Amount = amount, A = a, Flags = undo ? OpFlags.Undo : 0, Mask = BondIds.NoMask };
        }

        static int Box(PyBridgeState state, float half = Half)
        {
            PyWorld* w = state.World;
            return w->Shapes.AddBox(default, new V3(half), Q.Identity);
        }

        static Pose At(float x, float y, float z) => new Pose(Q.Identity, new V3(x, y, z));

        static PyBridgeState Weightless(int capacity, int slots, int maxAnchors = 8, int window = 64)
        {
            var state = PyBridgeState.WithOwnWorld(capacity, slots: slots, maxAnchors: maxAnchors, snapshotWindow: window);
            state.World->Gravity = default;
            return state;
        }

        [Fact]
        public void ImpulseAddsImpulseOverMassAlongOneAxisAndIgnoresStaticsAndUndo()
        {
            using var state = Weightless(64, 4);
            int shape = Box(state);
            int ball = state.World->AddDynamic(shape, At(0, 0, 0), 2f, Filter.Default);
            int wall = state.World->AddStatic(shape, At(5, 0, 0), Filter.Default);
            state.BindSlot(0, ball);
            state.BindSlot(1, wall);

            var op = Op(BondPorts.PyImpulse, 3000, 1);
            state.Handle(ref op, 0);
            Assert.Equal(1.5f, state.World->Motions.Ptr[ball].Linear.y);
            op = Op(BondPorts.PyImpulse, -1000, 2);
            state.Handle(ref op, 0);
            Assert.Equal(-0.5f, state.World->Motions.Ptr[ball].Linear.z);
            op = Op(BondPorts.PyImpulse, 3000, 1, undo: true);
            state.Handle(ref op, 0);
            Assert.Equal(1.5f, state.World->Motions.Ptr[ball].Linear.y);
            op = Op(BondPorts.PyImpulse, 3000, 0);
            state.Handle(ref op, 1);
            Assert.Equal(default, state.World->Motions.Ptr[wall].Linear);
            op = Op(BondPorts.PyImpulse, 3000, 7);
            state.Handle(ref op, 0);
            Assert.Equal(1, state.IgnoredOps);
            op = Op(BondPorts.PyImpulse, 3000, 0);
            state.Handle(ref op, 3);
            state.Handle(ref op, BondIds.NoSlot);
            Assert.Equal(0f, state.World->Motions.Ptr[ball].Linear.x);
        }

        [Fact]
        public void DisableSetsNoCollideInTheBaseModeAndLayersChangeTheBaseFilterSoTheyOutliveSpans()
        {
            using var state = Weightless(64, 2);
            int shape = Box(state);
            var start = new Filter(0b0010u, 0xffffffffu);
            int body = state.World->AddDynamic(shape, At(0, 0, 0), 1f, start);
            state.BindSlot(0, body);
            ref Body b = ref state.World->Bodies.Ptr[body];

            var off = Op(BondPorts.PySetEnable, 0);
            state.Handle(ref off, 0);
            state.Handle(ref off, 0);
            Assert.True(state.IsDisabled(0));
            var layer = Op(BondPorts.PySetLayer, 1, 4);
            state.Handle(ref layer, 0);
            state.World->ApplySpans(0);
            Assert.True((b.Mode & Modes.NoCollide) != 0);
            Assert.Equal(0b10010u, b.Filter.BelongsTo);

            var offUndo = Op(BondPorts.PySetEnable, 0, undo: true);
            state.Handle(ref offUndo, 0);
            state.World->ApplySpans(0);
            Assert.False(state.IsDisabled(0));
            Assert.Equal(0u, b.Mode & Modes.NoCollide);
            Assert.Equal(start.CollidesWith, b.Filter.CollidesWith);

            var layerUndo = Op(BondPorts.PySetLayer, 1, 4, undo: true);
            state.Handle(ref layerUndo, 0);
            Assert.Equal(0b0010u, b.Filter.BelongsTo);
            Assert.Equal(0b0010u, b.BaseFilter.BelongsTo);
            var badLayer = Op(BondPorts.PySetLayer, 1, 32);
            state.Handle(ref badLayer, 0);
            Assert.Equal(0b0010u, b.Filter.BelongsTo);
        }

        [Fact]
        public void TeleportMovesToTheAnchorAndStopsADynamicBodyAndMovesAStaticOne()
        {
            using var state = Weightless(64, 2, maxAnchors: 4);
            int shape = Box(state);
            int ball = state.World->AddDynamic(shape, At(0, 0, 0), 1f, Filter.Default);
            int door = state.World->AddStatic(shape, At(9, 0, 0), Filter.Default);
            state.BindSlot(0, ball);
            state.BindSlot(1, door);
            state.SetAnchor(2, At(3, 4, 5));
            state.World->Motions.Ptr[ball].Linear = new V3(1f);

            var op = Op(BondPorts.PyTeleport, 0, 2);
            state.Handle(ref op, 0);
            state.Handle(ref op, 1);
            Assert.Equal(new V3(3, 4, 5), state.World->Bodies.Ptr[ball].Pose.pos);
            Assert.Equal(default, state.World->Motions.Ptr[ball].Linear);
            Assert.Equal(new V3(3, 4, 5), state.World->Bodies.Ptr[door].Pose.pos);

            var far = Op(BondPorts.PyTeleport, 0, 4);
            state.Handle(ref far, 0);
            Assert.Equal(new V3(3, 4, 5), state.World->Bodies.Ptr[ball].Pose.pos);
        }

        [Fact]
        public void PyTriggerEventsBecomeEnterAndLeaveEdgesForMatchingLayersAndLeaveWhenDisabled()
        {
            using var state = Weightless(64, 4);
            int shape = Box(state);
            int lava = state.World->AddStatic(shape, At(0, 0, 0), new Filter(1u << 3, 1u << 0));
            int hero = state.World->AddDynamic(shape, At(10, 0, 0), 1f, new Filter(1u << 0, 1u << 3));
            int ghost = state.World->AddDynamic(shape, At(10, 0, 3), 1f, new Filter(1u << 5, 1u << 3));
            state.BindSlot(0, hero);
            state.BindSlot(1, ghost);
            state.BindSlot(2, lava);
            Assert.True(state.AddTrigger(lava, 300));
            Assert.False(state.AddTrigger(99, 1));
            var edges = new List<Edge>();

            state.Step(Dt, edges);
            Assert.Empty(edges);

            state.World->Bodies.Ptr[hero].Pose = At(0.5f, 0, 0);
            state.World->Bodies.Ptr[ghost].Pose = At(0.5f, 0, 0.2f);
            state.Step(Dt, edges);
            Assert.Single(edges);
            Assert.Equal(new Edge(EdgeKind.TriggerEnter, 300, 0, 2), edges[0]);

            edges.Clear();
            state.Step(Dt, edges);
            Assert.Empty(edges);

            var off = Op(BondPorts.PySetEnable, 0);
            state.Handle(ref off, 0);
            state.Step(Dt, edges);
            Assert.Single(edges);
            Assert.Equal(new Edge(EdgeKind.TriggerLeave, 300, 0, 2), edges[0]);

            edges.Clear();
            var on = Op(BondPorts.PySetEnable, 1);
            state.Handle(ref on, 0);
            var layer = Op(BondPorts.PySetLayer, 1, 0);
            state.Handle(ref layer, 1);
            state.Step(Dt, edges);
            Assert.Equal(2, edges.Count);
            Assert.Contains(new Edge(EdgeKind.TriggerEnter, 300, 0, 2), edges);
            Assert.Contains(new Edge(EdgeKind.TriggerEnter, 300, 1, 2), edges);
        }

        [Fact]
        public void PyContactEventsBecomeTouchEdgesNamedByTheOtherBodysTouchId()
        {
            using var state = PyBridgeState.WithOwnWorld(64, slots: 4);
            int ground = state.World->AddStatic(state.World->Shapes.AddBox(default, new V3(10f, 0.5f, 10f), Q.Identity), At(0, -0.5f, 0), Filter.Default);
            int crate = state.World->AddDynamic(Box(state), At(0, 0.52f, 0), 1f, Filter.Default);
            state.BindSlot(3, crate);
            Assert.True(state.SetTouch(ground, 7));
            var edges = new List<Edge>();

            int frame = 0;
            while (edges.Count == 0 && frame++ < 60) state.Step(Dt, edges);
            Assert.Single(edges);
            Assert.Equal(new Edge(EdgeKind.ContactEnter, 7, 3, BondIds.NoSlot), edges[0]);

            edges.Clear();
            for (int i = 0; i < 10; i++) state.Step(Dt, edges);
            Assert.Empty(edges);

            var jump = Op(BondPorts.PyImpulse, 20000, 1);
            state.Handle(ref jump, 3);
            frame = 0;
            while (edges.Count == 0 && frame++ < 30) state.Step(Dt, edges);
            Assert.Single(edges);
            Assert.Equal(new Edge(EdgeKind.ContactLeave, 7, 3, BondIds.NoSlot), edges[0]);
        }

        [Fact]
        public void PortsWakeASleepingBodySoDisablingItRaisesTheLeaveAndAnImpulseMovesIt()
        {
            using var state = PyBridgeState.WithOwnWorld(64, slots: 4);
            int ground = state.World->AddStatic(state.World->Shapes.AddBox(default, new V3(10f, 0.5f, 10f), Q.Identity), At(0, -0.5f, 0), Filter.Default);
            int crate = state.World->AddDynamic(Box(state), At(0, 0.5f, 0), 1f, Filter.Default);
            state.BindSlot(0, crate);
            state.SetTouch(ground, 4);
            var edges = new List<Edge>();
            int frame = 0;
            while ((state.World->Bodies.Ptr[crate].Flags & BodyFlags.Sleeping) == 0 && frame++ < 600) state.Step(Dt, edges);
            Assert.True((state.World->Bodies.Ptr[crate].Flags & BodyFlags.Sleeping) != 0, "never slept");
            Assert.Contains(new Edge(EdgeKind.ContactEnter, 4, 0, BondIds.NoSlot), edges);

            edges.Clear();
            var off = Op(BondPorts.PySetEnable, 0);
            state.Handle(ref off, 0);
            for (int i = 0; i < 3; i++) state.Step(Dt, edges);
            Assert.Contains(new Edge(EdgeKind.ContactLeave, 4, 0, BondIds.NoSlot), edges);

            var on = Op(BondPorts.PySetEnable, 1);
            state.Handle(ref on, 0);
            state.World->Bodies.Ptr[crate].Pose = At(0, 0.5f, 0);
            state.World->Motions.Ptr[crate].Linear = default;
            frame = 0;
            while ((state.World->Bodies.Ptr[crate].Flags & BodyFlags.Sleeping) == 0 && frame++ < 600) state.Step(Dt, edges);
            var jump = Op(BondPorts.PyImpulse, 5000, 1);
            state.Handle(ref jump, 0);
            float y = state.World->Bodies.Ptr[crate].Pose.pos.y;
            state.Step(Dt, edges);
            Assert.True(state.World->Bodies.Ptr[crate].Pose.pos.y > y);
        }

        [Fact]
        public void JointPortsOpenAndCloseAJointAndUndoReversesThem()
        {
            using var state = Weightless(16, 2);
            int shape = Box(state);
            int a = state.World->AddDynamic(shape, At(0, 0, 0), 1f, Filter.Default);
            int b = state.World->AddDynamic(shape, At(2, 0, 0), 1f, Filter.Default);
            int joint = state.World->AddJoint(Joint.Rope(a, default, b, default, 2f));
            ref Joint j = ref state.World->Joints.Ptr[joint];

            var open = Op(BondPorts.PyJointOpen, 0, (ushort)joint);
            state.Handle(ref open, 0);
            Assert.Equal(0, j.Enabled);
            var openUndo = Op(BondPorts.PyJointOpen, 0, (ushort)joint, undo: true);
            state.Handle(ref openUndo, 0);
            Assert.Equal(1, j.Enabled);
            j.Broken = 1;
            j.Enabled = 0;
            var close = Op(BondPorts.PyJointClose, 0, (ushort)joint);
            state.Handle(ref close, 0);
            Assert.Equal(1, j.Enabled);
            Assert.Equal(0, j.Broken);
            var missing = Op(BondPorts.PyJointClose, 0, 9);
            state.Handle(ref missing, 0);
            Assert.Equal(1, state.IgnoredOps);
        }

        [Fact]
        public void TimeScaleSetsTheStepLengthAndZeroPausesTheWorldWhileAHostDrivenWorldIsOnlyRead()
        {
            using var state = Weightless(16, 2);
            int ball = state.World->AddDynamic(Box(state), At(0, 0, 0), 1f, Filter.Default);
            state.World->Motions.Ptr[ball].Linear = new V3(6f, 0, 0);
            var edges = new List<Edge>();

            var half = Op(BondPorts.PySetTimeScale, 500);
            state.Handle(ref half, 0);
            state.Step(0.1f, edges);
            Assert.Equal(0.05f, state.World->FixedDelta);
            Assert.Equal(1L, state.World->Tick);

            var stop = Op(BondPorts.PySetTimeScale, 0);
            state.Handle(ref stop, 0);
            var x = state.World->Bodies.Ptr[ball].Pose.pos.x;
            state.Step(0.1f, edges);
            Assert.Equal(1L, state.World->Tick);
            Assert.Equal(x, state.World->Bodies.Ptr[ball].Pose.pos.x);

            stop.Flags = OpFlags.Undo;
            state.Handle(ref stop, 0);
            state.DrivesWorld = false;
            state.Step(0.1f, edges);
            Assert.Equal(1L, state.World->Tick);
            state.World->Step();
            Assert.Equal(2L, state.World->Tick);
        }

        [Fact]
        public void TranslateMatchesASlowLinearScanEdgeForEdgeOverARandomRun()
        {
            const int Slots = 40, Tagged = 24, Frames = 300;
            var rng = new Random(1234);
            using var state = Weightless(256, Slots, maxAnchors: 8);
            int shape = Box(state);
            var tags = new ushort[256];
            Array.Fill(tags, PyLink.NoTag);
            for (int t = 0; t < Tagged; t++)
            {
                int body = t % 3 == 0
                    ? state.World->AddStatic(shape, At(rng.Next(-5, 6), 0, rng.Next(-5, 6)), new Filter(1u << (t % 4), 0xfu))
                    : state.World->AddKinematic(shape, At(rng.Next(-5, 6), 0, rng.Next(-5, 6)), new Filter(1u << (t % 4), 0xfu));
                ushort id = (ushort)(100 + t);
                if (t % 2 == 0) state.AddTrigger(body, id); else state.SetTouch(body, id);
                tags[body] = id;
                if (t % 5 == 0) state.BindSlot((uint)(Slots - 1 - t / 5), body);
            }
            for (int s = 0; s < Slots - 5; s++)
                state.BindSlot((uint)s, state.World->AddDynamic(shape, At(rng.Next(-6, 7), 0, rng.Next(-6, 7)), 1f, new Filter(1u << (s % 4), 0xfu)));
            for (int a = 0; a < 8; a++) state.SetAnchor((ushort)a, At(rng.Next(-6, 7), 0, rng.Next(-6, 7)));

            var fast = new List<Edge>();
            var slow = new List<Edge>();
            var scan = new List<Edge>();
            var indexed = new List<Edge>();
            int total = 0, skipped = 0;
            for (int f = 0; f < Frames; f++)
            {
                for (int k = 0; k < 6; k++)
                {
                    uint slot = (uint)rng.Next(Slots);
                    var op = rng.Next(5) switch
                    {
                        0 => Op(BondPorts.PyImpulse, rng.Next(-4000, 4001), (ushort)(rng.Next(2) * 2)),
                        1 => Op(BondPorts.PySetEnable, rng.Next(2)),
                        2 => Op(BondPorts.PySetLayer, rng.Next(2), (ushort)rng.Next(4)),
                        3 => Op(BondPorts.PyTeleport, 0, (ushort)rng.Next(8)),
                        _ => Op(BondPorts.PyImpulse, rng.Next(-4000, 4001), 0, undo: true),
                    };
                    state.Handle(ref op, slot);
                }
                if (f % 3 != 0)
                {
                    fast.Clear();
                    slow.Clear();
                    scan.Clear();
                    indexed.Clear();
                }
                state.Step(Dt, fast);
                fixed (ushort* tp = tags)
                    PyEdges.TranslateSlow(state.World->Events.Ptr, state.World->Events.Length, state.SlotBodies, Slots, tp, tags.Length, slow);
                PyEdges.Translate(state.World->Events.Ptr, state.World->Events.Length, state.LinkTable, state.LinkCount, scan);
                Assert.Equal(slow, fast);
                PyEdges.Translate(state.World->Events.Ptr, state.World->Transitions.Ptr, state.World->Transitions.Length, state.LinkTable, state.LinkCount, indexed);
                Assert.Equal(slow, scan);
                Assert.Equal(slow, indexed);
                skipped += state.World->Events.Length - state.World->Transitions.Length;
                total += fast.Count;
            }
            Assert.True(total > 50, "edges: " + total);
            Assert.True(skipped > 50, "stays: " + skipped);
        }

        static ulong Hash(PyBridgeState state) => state.World->Digest();

        static PyBridgeState Pile(int crates, int slots)
        {
            var state = PyBridgeState.WithOwnWorld(crates + 8, slots: slots, maxAnchors: 4, snapshotWindow: 128);
            int ground = state.World->AddStatic(state.World->Shapes.AddBox(default, new V3(20f, 0.5f, 20f), Q.Identity), At(0, -0.5f, 0), Filter.Default);
            state.SetTouch(ground, 1);
            int pad = state.World->AddStatic(state.World->Shapes.AddBox(default, new V3(1.5f, 1f, 1.5f), Q.Identity), At(2, 1f, 0), Filter.Default);
            state.AddTrigger(pad, 2);
            int shape = Box(state);
            for (int i = 0; i < crates; i++)
            {
                int c = state.World->AddDynamic(shape, At((i % 4) * 1.1f - 1.5f, 0.55f + (i / 4) * 1.05f, (i % 3) * 0.1f), 1f, Filter.Default);
                if (i < slots) state.BindSlot((uint)i, c);
            }
            state.SetAnchor(0, At(2, 3, 0));
            int a = state.BodyOf(0), b = state.BodyOf(1);
            state.World->AddJoint(Joint.Rope(a, default, b, default, 1.6f));
            return state;
        }

        static void Drive(PyBridgeState state, int frame, int slots, List<Edge> edges)
        {
            var rng = new Random(frame * 7919 + 13);
            for (int k = 0; k < 2; k++)
            {
                var op = rng.Next(6) switch
                {
                    0 => Op(BondPorts.PyTeleport, 0, 0),
                    1 => Op(BondPorts.PySetEnable, rng.Next(2)),
                    2 => Op(BondPorts.PyJointOpen, 0, 0, undo: rng.Next(2) == 0),
                    _ => Op(BondPorts.PyImpulse, rng.Next(-3000, 3001), (ushort)rng.Next(3)),
                };
                state.Handle(ref op, (uint)rng.Next(slots));
            }
            state.Step(Dt, edges);
        }

        [Fact]
        public void RewindAndResimulateMatchAStraightRunBitForBitAndBringBackARemovedBody()
        {
            const int Crates = 16, Slots = 8, Frames = 120, From = 50, At2 = 95;
            var straightHash = new ulong[Frames];
            var straightEdges = new List<Edge>[Frames];
            using (var a = Pile(Crates, Slots))
            {
                for (int f = 0; f < Frames; f++)
                {
                    a.CaptureSnapshot((uint)f);
                    straightEdges[f] = new List<Edge>();
                    Drive(a, f, Slots, straightEdges[f]);
                    straightHash[f] = Hash(a);
                }
            }
            int edgeTotal = 0;
            foreach (var e in straightEdges) edgeTotal += e.Count;
            Assert.True(edgeTotal > 10, "edges: " + edgeTotal);

            using var b = Pile(Crates, Slots);
            var scratch = new List<Edge>();
            for (int f = 0; f < At2; f++)
            {
                b.CaptureSnapshot((uint)f);
                Drive(b, f, Slots, scratch);
            }
            Assert.True(b.RestoreSnapshot(From));
            for (int f = From; f < Frames; f++)
            {
                b.CaptureSnapshot((uint)f);
                var edges = new List<Edge>();
                Drive(b, f, Slots, edges);
                Assert.Equal(straightHash[f], Hash(b));
                Assert.Equal(straightEdges[f], edges);
            }

            int removed = b.BodyOf(2);
            b.World->Remove(removed);
            Assert.True(b.RestoreSnapshot(100));
            Assert.True(b.World->Bodies.Ptr[removed].IsAlive);
            Assert.Equal(removed, b.BodyOf(2));
            Assert.False(b.CanRestore(500));
            Assert.False(b.RestoreSnapshot(500));
            Assert.Contains("py", b.RestoreRefusal);
        }

        [Fact]
        public void StepTranslateCaptureAndRestoreAllocateNothingWhenWarm()
        {
            const int Crates = 256;
            using var state = Pile(Crates, Crates);
            var edges = new List<Edge>(Crates * 16);
            for (int i = 0; i < 60; i++) { edges.Clear(); state.CaptureSnapshot((uint)i); Drive(state, i, Crates, edges); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 60; i < 200; i++)
            {
                edges.Clear();
                state.CaptureSnapshot((uint)i);
                state.Step(Dt, edges);
                if (i % 40 == 0) state.RestoreSnapshot((uint)(i - 2));
            }
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void BindingASlotToAnotherBodyMovesTheLinkAndADeadBodyIsNoTarget()
        {
            using var state = Weightless(16, 3);
            int shape = Box(state);
            int x = state.World->AddDynamic(shape, At(0, 0, 0), 1f, Filter.Default);
            int y = state.World->AddDynamic(shape, At(3, 0, 0), 1f, Filter.Default);
            state.BindSlot(0, x);
            state.BindSlot(1, x);
            Assert.Equal(-1, state.BodyOf(0));
            Assert.Equal(x, state.BodyOf(1));
            Assert.Equal(1u, state.LinkOf(x).Slot);
            state.BindSlot(1, y);
            Assert.Equal(BondIds.NoSlot, state.LinkOf(x).Slot);
            Assert.Equal(1u, state.LinkOf(y).Slot);
            state.World->Remove(y);
            Assert.Equal(-1, state.BodyOf(1));
            state.BindSlot(2, 500);
            Assert.Equal(-1, state.BodyOf(2));
            Assert.Equal(PyLink.None.Slot, state.LinkOf(-1).Slot);
        }

        [Fact]
        public void HostBridgeOnlyTakesPyPortsAndOwnsItsState()
        {
            var state = PyBridgeState.WithOwnWorld(16, slots: 2);
            int shape = Box(state);
            state.BindSlot(0, state.World->AddDynamic(shape, At(0, 0, 0), 1f, Filter.Default));
            using (var bridge = new PyHostBridge(state, ownsState: true))
            {
                Assert.Equal("py", bridge.Name);
                var gi = Op(BondPorts.GiPlace, 5000, 1);
                bridge.Handle(ref gi, 0);
                Assert.Equal(0, state.IgnoredOps);
                var unknown = Op(BondPorts.PyLast, 1);
                bridge.Handle(ref unknown, 0);
                Assert.Equal(1, state.IgnoredOps);
                var scale = Op(BondPorts.PySetTimeScale, 250);
                bridge.Handle(ref scale, 0);
                Assert.Equal(250, state.TimeScalePermille);
                scale.Flags = OpFlags.Undo;
                bridge.Handle(ref scale, 0);
                Assert.Equal(1000, state.TimeScalePermille);
                var edges = new List<Edge>();
                bridge.Step(0, Dt, edges);
                Assert.Equal(1L, state.World->Tick);
                bridge.CaptureSnapshot(1);
                Assert.True(bridge.CanRestore(1));
                Assert.True(bridge.RestoreSnapshot(1));
            }
            var after = Op(BondPorts.PyImpulse, 1000, 0);
            state.Handle(ref after, 0);
            Assert.Equal(1, state.IgnoredOps);
        }
    }
}
