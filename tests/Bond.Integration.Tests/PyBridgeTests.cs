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
        const float Half = 0.6f;

        static BondOp Op(byte kind, int amount, ushort a = 0, bool undo = false)
        {
            return new BondOp { Kind = (OpKind)kind, Amount = amount, A = a, Flags = undo ? OpFlags.Undo : 0, Mask = BondIds.NoMask };
        }

        static int Box(PyBridgeState state)
        {
            PyWorld* w = state.World;
            return w->Shapes.AddBox(default, new V3(Half), Q.Identity);
        }

        static Pose At(float x, float y, float z) => new Pose(Q.Identity, new V3(x, y, z));

        [Fact]
        public void ImpulseAddsImpulseOverMassAlongOneAxisAndIgnoresStaticsAndUndo()
        {
            using var state = PyBridgeState.WithOwnWorld(64, slots: 4);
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
        public void DisableClearsTheFilterAndEnableOrItsUndoBringsItBackWithLayerChangesMadeMeanwhile()
        {
            using var state = PyBridgeState.WithOwnWorld(64, slots: 2);
            int shape = Box(state);
            var start = new Filter(0b0010u, 0xffffffffu);
            int body = state.World->AddDynamic(shape, At(0, 0, 0), 1f, start);
            state.BindSlot(0, body);
            ref Body b = ref state.World->Bodies.Ptr[body];

            var off = Op(BondPorts.PySetEnable, 0);
            state.Handle(ref off, 0);
            Assert.True(state.IsDisabled(0));
            Assert.True(b.Filter.IsEmpty);
            Assert.True(b.BaseFilter.IsEmpty);
            state.Handle(ref off, 0);

            var layer = Op(BondPorts.PySetLayer, 1, 4);
            state.Handle(ref layer, 0);
            Assert.True(b.Filter.IsEmpty);

            var offUndo = Op(BondPorts.PySetEnable, 0, undo: true);
            state.Handle(ref offUndo, 0);
            Assert.False(state.IsDisabled(0));
            Assert.Equal(0b10010u, b.Filter.BelongsTo);
            Assert.Equal(0b10010u, b.BaseFilter.BelongsTo);
            Assert.Equal(start.CollidesWith, b.Filter.CollidesWith);

            var layerUndo = Op(BondPorts.PySetLayer, 1, 4, undo: true);
            state.Handle(ref layerUndo, 0);
            Assert.Equal(0b0010u, b.Filter.BelongsTo);
            var badLayer = Op(BondPorts.PySetLayer, 1, 32);
            state.Handle(ref badLayer, 0);
            Assert.Equal(0b0010u, b.Filter.BelongsTo);
        }

        [Fact]
        public void TeleportMovesToTheAnchorAndStopsADynamicBodyAndMovesAStaticOne()
        {
            using var state = PyBridgeState.WithOwnWorld(64, slots: 2, maxAnchors: 4);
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
        public void TriggersRaiseEnterAndLeaveEdgesOnlyForMatchingLayersAndLeaveWhenDisabled()
        {
            using var state = PyBridgeState.WithOwnWorld(64, slots: 4, maxTriggers: 4);
            int shape = Box(state);
            int lava = state.World->AddStatic(shape, At(0, 0, 0), new Filter(1u << 3, 1u << 0));
            int hero = state.World->AddDynamic(shape, At(10, 0, 0), 1f, new Filter(1u << 0, 1u << 3));
            int ghost = state.World->AddDynamic(shape, At(10, 0, 0), 1f, new Filter(1u << 5, 1u << 3));
            state.BindSlot(0, hero);
            state.BindSlot(1, ghost);
            Assert.True(state.AddTrigger(lava, 300));
            var edges = new List<Edge>();

            state.Step(edges);
            Assert.Empty(edges);

            state.World->Bodies.Ptr[hero].Pose = At(0.5f, 0, 0);
            state.World->Bodies.Ptr[ghost].Pose = At(0.5f, 0, 0);
            state.Step(edges);
            Assert.Single(edges);
            Assert.Equal(EdgeKind.TriggerEnter, edges[0].Kind);
            Assert.Equal((ushort)300, edges[0].Id);
            Assert.Equal(0u, edges[0].Slot);
            Assert.True(state.IsInside(0, 0));
            Assert.False(state.IsInside(1, 0));

            edges.Clear();
            state.Step(edges);
            Assert.Empty(edges);

            var off = Op(BondPorts.PySetEnable, 0);
            state.Handle(ref off, 0);
            state.Step(edges);
            Assert.Single(edges);
            Assert.Equal(EdgeKind.TriggerLeave, edges[0].Kind);

            edges.Clear();
            var on = Op(BondPorts.PySetEnable, 1);
            state.Handle(ref on, 0);
            var layer = Op(BondPorts.PySetLayer, 1, 0);
            state.Handle(ref layer, 1);
            state.Step(edges);
            Assert.Equal(2, edges.Count);
            Assert.Equal(0u, edges[0].Slot);
            Assert.Equal(1u, edges[1].Slot);
        }

        sealed class Reference
        {
            public V3[] Pos;
            public V3[] Vel;
            public uint[] Layer;
            public uint[] Saved;
            public bool[] Off;
            public bool[,] In;
            public V3[] TriggerPos;
            public uint[] TriggerCollides;
        }

        [Fact]
        public void RandomOpsAndMovesMatchASlowReferenceEdgeForEdge()
        {
            const int Slots = 24, Triggers = 7, Frames = 400;
            var rng = new Random(1234);
            using var state = PyBridgeState.WithOwnWorld(256, slots: Slots, maxTriggers: Triggers, maxAnchors: 8);
            int shape = Box(state);
            var r = new Reference
            {
                Pos = new V3[Slots], Vel = new V3[Slots], Layer = new uint[Slots], Saved = new uint[Slots], Off = new bool[Slots],
                In = new bool[Slots, Triggers], TriggerPos = new V3[Triggers], TriggerCollides = new uint[Triggers],
            };
            for (int t = 0; t < Triggers; t++)
            {
                r.TriggerPos[t] = new V3(rng.Next(-6, 7) * 0.5f, 0, rng.Next(-6, 7) * 0.5f);
                r.TriggerCollides[t] = (uint)rng.Next(1, 16);
                int body = state.World->AddStatic(shape, new Pose(Q.Identity, r.TriggerPos[t]), new Filter(1u << 31, r.TriggerCollides[t]));
                state.AddTrigger(body, (ushort)(100 + t));
            }
            var bodies = new int[Slots];
            for (int s = 0; s < Slots; s++)
            {
                r.Layer[s] = (uint)rng.Next(1, 16);
                r.Pos[s] = new V3(rng.Next(-8, 9) * 0.5f, 0, rng.Next(-8, 9) * 0.5f);
                bodies[s] = state.World->AddDynamic(shape, new Pose(Q.Identity, r.Pos[s]), 4f, new Filter(r.Layer[s], 1u << 31));
                state.BindSlot((uint)s, bodies[s]);
            }
            var anchors = new V3[8];
            for (ushort a = 0; a < 8; a++)
            {
                anchors[a] = new V3(rng.Next(-8, 9) * 0.5f, 0, rng.Next(-8, 9) * 0.5f);
                state.SetAnchor(a, new Pose(Q.Identity, anchors[a]));
            }

            var edges = new List<Edge>();
            var expected = new List<Edge>();
            for (int f = 0; f < Frames; f++)
            {
                for (int k = 0; k < 6; k++)
                {
                    int s = rng.Next(Slots);
                    bool undo = rng.Next(4) == 0;
                    switch (rng.Next(5))
                    {
                        case 0:
                        {
                            ushort axis = (ushort)rng.Next(3);
                            int amount = rng.Next(-4000, 4001);
                            var op = Op(BondPorts.PyImpulse, amount, axis, undo);
                            state.Handle(ref op, (uint)s);
                            if (!undo)
                            {
                                float dv = amount / 1000f * 0.25f;
                                if (axis == 0) r.Vel[s].x += dv; else if (axis == 1) r.Vel[s].y += dv; else r.Vel[s].z += dv;
                            }
                            break;
                        }
                        case 1:
                        {
                            int amount = rng.Next(2);
                            var op = Op(BondPorts.PySetEnable, amount, 0, undo);
                            state.Handle(ref op, (uint)s);
                            bool enable = (amount != 0) != undo;
                            if (enable && r.Off[s]) { r.Off[s] = false; r.Layer[s] = r.Saved[s]; }
                            else if (!enable && !r.Off[s]) { r.Off[s] = true; r.Saved[s] = r.Layer[s]; r.Layer[s] = 0; }
                            break;
                        }
                        case 2:
                        {
                            ushort layer = (ushort)rng.Next(5);
                            int amount = rng.Next(2);
                            var op = Op(BondPorts.PySetLayer, amount, layer, undo);
                            state.Handle(ref op, (uint)s);
                            bool on = (amount != 0) != undo;
                            uint bit = 1u << layer;
                            if (r.Off[s]) r.Saved[s] = on ? r.Saved[s] | bit : r.Saved[s] & ~bit;
                            else r.Layer[s] = on ? r.Layer[s] | bit : r.Layer[s] & ~bit;
                            break;
                        }
                        case 3:
                        {
                            ushort a = (ushort)rng.Next(8);
                            var op = Op(BondPorts.PyTeleport, 0, a, undo);
                            state.Handle(ref op, (uint)s);
                            if (!undo) { r.Pos[s] = anchors[a]; r.Vel[s] = default; }
                            break;
                        }
                        default:
                        {
                            var p = new V3(rng.Next(-8, 9) * 0.5f, 0, rng.Next(-8, 9) * 0.5f);
                            state.World->Bodies.Ptr[bodies[s]].Pose = new Pose(Q.Identity, p);
                            r.Pos[s] = p;
                            break;
                        }
                    }
                }

                edges.Clear();
                expected.Clear();
                state.Step(edges);
                for (int s = 0; s < Slots; s++)
                {
                    for (int t = 0; t < Triggers; t++)
                    {
                        V3 d = r.Pos[s] - r.TriggerPos[t];
                        bool touching = MathF.Abs(d.x) <= 2 * Half && MathF.Abs(d.y) <= 2 * Half && MathF.Abs(d.z) <= 2 * Half;
                        bool now = !r.Off[s] && touching && (r.Layer[s] & r.TriggerCollides[t]) != 0;
                        if (now == r.In[s, t]) continue;
                        r.In[s, t] = now;
                        expected.Add(new Edge(now ? EdgeKind.TriggerEnter : EdgeKind.TriggerLeave, (ushort)(100 + t), (uint)s));
                    }
                }
                Assert.Equal(expected.Count, edges.Count);
                for (int i = 0; i < edges.Count; i++)
                {
                    Assert.Equal(expected[i].Kind, edges[i].Kind);
                    Assert.Equal(expected[i].Id, edges[i].Id);
                    Assert.Equal(expected[i].Slot, edges[i].Slot);
                }
                for (int s = 0; s < Slots; s++)
                {
                    Assert.Equal(r.Vel[s], state.World->Motions.Ptr[bodies[s]].Linear);
                    Assert.Equal(r.Off[s], state.IsDisabled((uint)s));
                    Assert.Equal(r.Layer[s], state.World->Bodies.Ptr[bodies[s]].Filter.BelongsTo);
                }
            }
        }

        static ulong Hash(PyBridgeState state)
        {
            ulong h = 1469598103934665603UL;
            int n = state.World->Bodies.Length;
            byte* bodies = (byte*)state.World->Bodies.Ptr;
            byte* motions = (byte*)state.World->Motions.Ptr;
            for (int i = 0; i < n * sizeof(Body); i++) h = (h ^ bodies[i]) * 1099511628211UL;
            for (int i = 0; i < n * sizeof(Motion); i++) h = (h ^ motions[i]) * 1099511628211UL;
            for (uint s = 0; s < (uint)state.Slots; s++)
            {
                h = (h ^ (state.IsDisabled(s) ? 1UL : 0UL)) * 1099511628211UL;
                for (int t = 0; t < state.TriggerCount; t++) h = (h ^ (state.IsInside(s, t) ? 1UL : 0UL)) * 1099511628211UL;
            }
            return (h ^ (ulong)state.TimeScalePermille) * 1099511628211UL;
        }

        static void Churn(PyBridgeState state, Random rng, int slots, List<Edge> edges)
        {
            for (int k = 0; k < 4; k++)
            {
                uint s = (uint)rng.Next(slots);
                var op = rng.Next(4) switch
                {
                    0 => Op(BondPorts.PyImpulse, rng.Next(-3000, 3001), (ushort)rng.Next(3)),
                    1 => Op(BondPorts.PySetEnable, rng.Next(2)),
                    2 => Op(BondPorts.PyTeleport, 0, (ushort)rng.Next(4)),
                    _ => Op(BondPorts.PySetTimeScale, rng.Next(0, 2000)),
                };
                state.Handle(ref op, s);
            }
            state.Step(edges);
        }

        [Fact]
        public void RewindRestoresBodiesMotionsAndTriggerStateBitExactAndRefusesAfterARemove()
        {
            const int Slots = 16;
            using var state = PyBridgeState.WithOwnWorld(128, slots: Slots, maxTriggers: 4, maxAnchors: 4, snapshotWindow: 16);
            int shape = Box(state);
            for (int t = 0; t < 3; t++)
                state.AddTrigger(state.World->AddStatic(shape, At(t * 2, 0, 0), Filter.Default), (ushort)t);
            for (ushort a = 0; a < 4; a++) state.SetAnchor(a, At(a, 0, 0));
            for (int s = 0; s < Slots; s++)
                state.BindSlot((uint)s, state.World->AddDynamic(shape, At(s, 0, 0), 1f, Filter.Default));
            var rng = new Random(7);
            var edges = new List<Edge>();
            var hashes = new ulong[12];
            for (uint f = 0; f < 12; f++)
            {
                state.CaptureSnapshot(f);
                hashes[f] = Hash(state);
                Churn(state, rng, Slots, edges);
            }
            ulong end = Hash(state);
            var tail = new Random(99);
            for (int i = 0; i < 5; i++) Churn(state, tail, Slots, edges);

            Assert.True(state.RestoreSnapshot(5));
            Assert.Equal(hashes[5], Hash(state));
            Assert.True(state.RestoreSnapshot(3));
            Assert.Equal(hashes[3], Hash(state));
            Assert.NotEqual(hashes[3], end);

            state.World->Remove(state.BodyOf(2));
            Assert.False(state.CanRestore(4));
            Assert.False(state.RestoreSnapshot(4));
            Assert.Contains("py", state.RestoreRefusal);
        }

        [Fact]
        public void HandleAndStepAllocateNothingWhenWarm()
        {
            const int Slots = 1024;
            using var state = PyBridgeState.WithOwnWorld(Slots + 64, slots: Slots, maxTriggers: 32, maxAnchors: 4, snapshotWindow: 8);
            int shape = Box(state);
            for (int t = 0; t < 32; t++)
                state.AddTrigger(state.World->AddStatic(shape, At(t * 3, 0, 0), Filter.Default), (ushort)t);
            for (int s = 0; s < Slots; s++)
                state.BindSlot((uint)s, state.World->AddDynamic(shape, At(s % 96, 0, 0), 1f, Filter.Default));
            var edges = new List<Edge>(Slots * 8);
            var rng = new Random(3);
            for (int i = 0; i < 50; i++) { edges.Clear(); Churn(state, rng, Slots, edges); state.CaptureSnapshot((uint)i); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 50; i < 250; i++)
            {
                edges.Clear();
                Churn(state, rng, Slots, edges);
                state.CaptureSnapshot((uint)i);
                if (i % 40 == 0) state.RestoreSnapshot((uint)(i - 2));
            }
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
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
                var joint = Op(BondPorts.PyJointOpen, 1);
                bridge.Handle(ref joint, 0);
                Assert.Equal(1, state.IgnoredOps);
                var scale = Op(BondPorts.PySetTimeScale, 250);
                bridge.Handle(ref scale, 0);
                Assert.Equal(250, state.TimeScalePermille);
                scale.Flags = OpFlags.Undo;
                bridge.Handle(ref scale, 0);
                Assert.Equal(1000, state.TimeScalePermille);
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
