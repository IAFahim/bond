using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Bond;
using Py;
using PyWorld = global::Py.World;

namespace Sv.Bond
{
    public struct PyTrigger
    {
        public int Body;
        public ushort Id;
    }

    public unsafe sealed class PyBridgeState : IDisposable
    {
        public readonly int Slots;
        public readonly int MaxTriggers;
        public readonly int MaxAnchors;
        public readonly int SnapshotWindow;
        public readonly bool OwnsWorld;
        public int TimeScalePermille { get; private set; }
        public int IgnoredOps { get; private set; }
        public int TriggerCount => triggerCount;

        PyWorld* world;
        readonly int[] slotBody;
        readonly byte[] disabled;
        readonly Filter[] savedFilter;
        readonly Pose[] anchors;
        readonly PyTrigger[] triggers;
        readonly Aabb[] triggerBox;
        readonly int words;
        readonly ulong[] inside;
        readonly Snapshot[] snapshots;
        int triggerCount;
        bool disposed;

        sealed class Snapshot
        {
            public uint Frame;
            public bool Valid;
            public int BodyCount;
            public int TimeScale;
            public Body[] Bodies;
            public Motion[] Motions;
            public int[] SlotBody;
            public byte[] Disabled;
            public Filter[] SavedFilter;
            public ulong[] Inside;
        }

        public PyWorld* World => world;

        public PyBridgeState(PyWorld* world, int slots = 256, int maxTriggers = 64, int maxAnchors = 64, int snapshotWindow = 64, int bodyCapacity = 1024)
            : this(world, false, slots, maxTriggers, maxAnchors, snapshotWindow, bodyCapacity)
        {
        }

        PyBridgeState(PyWorld* world, bool ownsWorld, int slots, int maxTriggers, int maxAnchors, int snapshotWindow, int bodyCapacity)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            this.world = world;
            OwnsWorld = ownsWorld;
            Slots = Math.Max(1, slots);
            MaxTriggers = Math.Max(1, maxTriggers);
            MaxAnchors = Math.Max(1, maxAnchors);
            SnapshotWindow = Math.Max(8, snapshotWindow);
            TimeScalePermille = 1000;
            slotBody = new int[Slots];
            disabled = new byte[Slots];
            savedFilter = new Filter[Slots];
            anchors = new Pose[MaxAnchors];
            triggers = new PyTrigger[MaxTriggers];
            triggerBox = new Aabb[MaxTriggers];
            words = (MaxTriggers + 63) >> 6;
            inside = new ulong[Slots * words];
            for (int i = 0; i < Slots; i++) slotBody[i] = -1;
            for (int i = 0; i < MaxAnchors; i++) anchors[i] = Pose.Identity;
            int capacity = Math.Max(bodyCapacity, world->Bodies.Capacity);
            snapshots = new Snapshot[SnapshotWindow];
            for (int i = 0; i < SnapshotWindow; i++)
            {
                snapshots[i] = new Snapshot
                {
                    Bodies = new Body[capacity],
                    Motions = new Motion[capacity],
                    SlotBody = new int[Slots],
                    Disabled = new byte[Slots],
                    SavedFilter = new Filter[Slots],
                    Inside = new ulong[Slots * words],
                };
            }
        }

        public static PyBridgeState WithOwnWorld(int capacity = 1024, int slots = 256, int maxTriggers = 64, int maxAnchors = 64, int snapshotWindow = 64)
        {
            var w = (PyWorld*)NativeMemory.AllocZeroed((nuint)sizeof(PyWorld));
            *w = PyWorld.Create(capacity);
            try
            {
                return new PyBridgeState(w, true, slots, maxTriggers, maxAnchors, snapshotWindow, capacity);
            }
            catch
            {
                w->Dispose();
                NativeMemory.Free(w);
                throw;
            }
        }

        public void BindSlot(uint slot, int body)
        {
            if (slot >= (uint)Slots) return;
            slotBody[slot] = body;
            disabled[slot] = 0;
            Array.Clear(inside, (int)slot * words, words);
        }

        public int BodyOf(uint slot)
        {
            if (slot >= (uint)Slots) return -1;
            int body = slotBody[slot];
            if ((uint)body >= (uint)world->Bodies.Length || !world->Bodies.Ptr[body].IsAlive) return -1;
            return body;
        }

        public bool IsDisabled(uint slot) => slot < (uint)Slots && disabled[slot] != 0;

        public void SetAnchor(ushort anchor, Pose pose)
        {
            if (anchor < MaxAnchors) anchors[anchor] = pose;
        }

        public bool AddTrigger(int body, ushort id)
        {
            if (triggerCount == MaxTriggers) return false;
            triggers[triggerCount++] = new PyTrigger { Body = body, Id = id };
            return true;
        }

        public bool IsInside(uint slot, int trigger)
        {
            if (slot >= (uint)Slots || (uint)trigger >= (uint)triggerCount) return false;
            return (inside[(int)slot * words + (trigger >> 6)] & (1UL << (trigger & 63))) != 0;
        }

        public void Handle(ref BondOp op, uint target)
        {
            byte kind = (byte)op.Kind;
            if (!BondPorts.IsPy(kind) || disposed) return;
            bool undo = (op.Flags & OpFlags.Undo) != 0;
            int body = BodyOf(target);
            switch (kind)
            {
                case BondPorts.PyImpulse:
                    if (body >= 0 && !undo) Impulse(body, op.A, op.Amount / 1000f);
                    break;
                case BondPorts.PySetEnable:
                    if (body >= 0) SetEnabled(target, body, (op.Amount != 0) != undo);
                    break;
                case BondPorts.PySetLayer:
                    if (body >= 0 && op.A < 32) SetLayer(target, body, 1u << op.A, (op.Amount != 0) != undo);
                    break;
                case BondPorts.PySetTimeScale:
                    TimeScalePermille = undo ? 1000 : Math.Max(0, op.Amount);
                    break;
                case BondPorts.PyTeleport:
                    if (body >= 0 && !undo && op.A < MaxAnchors) Teleport(body, anchors[op.A]);
                    break;
                default:
                    IgnoredOps++;
                    break;
            }
        }

        void Impulse(int body, ushort axis, float amount)
        {
            if (axis > 2) { IgnoredOps++; return; }
            ref Motion m = ref world->Motions.Ptr[body];
            if (m.InvMass <= 0f) return;
            float dv = amount * m.InvMass;
            if (axis == 0) m.Linear.x += dv;
            else if (axis == 1) m.Linear.y += dv;
            else m.Linear.z += dv;
        }

        void SetEnabled(uint slot, int body, bool enable)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            if (enable)
            {
                if (disabled[slot] == 0) return;
                b.BaseFilter = savedFilter[slot];
                b.Filter = savedFilter[slot];
                disabled[slot] = 0;
                return;
            }
            if (disabled[slot] != 0) return;
            savedFilter[slot] = b.BaseFilter;
            b.BaseFilter = Filter.Zero;
            b.Filter = Filter.Zero;
            disabled[slot] = 1;
        }

        void SetLayer(uint slot, int body, uint bit, bool on)
        {
            if (disabled[slot] != 0)
            {
                ref Filter s = ref savedFilter[slot];
                s.BelongsTo = on ? s.BelongsTo | bit : s.BelongsTo & ~bit;
                return;
            }
            ref Body b = ref world->Bodies.Ptr[body];
            b.BaseFilter.BelongsTo = on ? b.BaseFilter.BelongsTo | bit : b.BaseFilter.BelongsTo & ~bit;
            b.Filter.BelongsTo = on ? b.Filter.BelongsTo | bit : b.Filter.BelongsTo & ~bit;
        }

        void Teleport(int body, Pose pose)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            if (!b.IsDynamic && (b.Flags & BodyFlags.Kinematic) == 0)
            {
                world->SetStaticPose(body, pose);
                return;
            }
            b.Pose = pose;
            ref Motion m = ref world->Motions.Ptr[body];
            m.Linear = default;
            m.Angular = default;
        }

        public void Step(List<Edge> outEdges)
        {
            if (disposed || triggerCount == 0) return;
            var bodies = world->Bodies.Ptr;
            int n = world->Bodies.Length;
            for (int t = 0; t < triggerCount; t++)
            {
                int tb = triggers[t].Body;
                triggerBox[t] = (uint)tb < (uint)n && bodies[tb].IsAlive
                    ? Aabb.Transform(bodies[tb].Pose, world->Shapes[bodies[tb].Shape].LocalBounds)
                    : new Aabb(new V3(1f), new V3(-1f));
            }
            for (int s = 0; s < Slots; s++)
            {
                int body = slotBody[s];
                bool live = (uint)body < (uint)n && bodies[body].IsAlive && disabled[s] == 0;
                int row = s * words;
                Aabb box = live ? Aabb.Transform(bodies[body].Pose, world->Shapes[bodies[body].Shape].LocalBounds) : default;
                for (int t = 0; t < triggerCount; t++)
                {
                    int tb = triggers[t].Body;
                    bool now = live && (uint)tb < (uint)n && box.Overlaps(triggerBox[t]) && Filter.IsEnabled(bodies[body].Filter, bodies[tb].Filter);
                    ref ulong word = ref inside[row + (t >> 6)];
                    ulong bit = 1UL << (t & 63);
                    if (now == ((word & bit) != 0)) continue;
                    word ^= bit;
                    outEdges?.Add(new Edge(now ? EdgeKind.TriggerEnter : EdgeKind.TriggerLeave, triggers[t].Id, (uint)s));
                }
            }
        }

        public void CaptureSnapshot(uint frame)
        {
            if (disposed) return;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            int n = world->Bodies.Length;
            if (snap.Bodies.Length < n)
            {
                int grow = Math.Max(n, snap.Bodies.Length * 2);
                snap.Bodies = new Body[grow];
                snap.Motions = new Motion[grow];
            }
            new Span<Body>(world->Bodies.Ptr, n).CopyTo(snap.Bodies);
            new Span<Motion>(world->Motions.Ptr, n).CopyTo(snap.Motions);
            Array.Copy(slotBody, snap.SlotBody, Slots);
            Array.Copy(disabled, snap.Disabled, Slots);
            Array.Copy(savedFilter, snap.SavedFilter, Slots);
            Array.Copy(inside, snap.Inside, inside.Length);
            snap.BodyCount = n;
            snap.TimeScale = TimeScalePermille;
            snap.Frame = frame;
            snap.Valid = true;
        }

        public bool CanRestore(uint frame)
        {
            if (disposed) return false;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            if (!snap.Valid || snap.Frame != frame || snap.BodyCount != world->Bodies.Length) return false;
            var bodies = world->Bodies.Ptr;
            for (int i = 0; i < snap.BodyCount; i++)
                if (bodies[i].IsAlive != snap.Bodies[i].IsAlive) return false;
            return true;
        }

        public string RestoreRefusal => "py (bodies were added or removed since the snapshot)";

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame)) return false;
            Snapshot snap = snapshots[frame % (uint)SnapshotWindow];
            int n = snap.BodyCount;
            bool staticMoved = false;
            var bodies = world->Bodies.Ptr;
            for (int i = 0; i < n; i++)
            {
                if (!bodies[i].IsDynamic && (bodies[i].Flags & BodyFlags.Kinematic) == 0 && !bodies[i].Pose.Equals(snap.Bodies[i].Pose))
                    staticMoved = true;
            }
            new ReadOnlySpan<Body>(snap.Bodies, 0, n).CopyTo(new Span<Body>(bodies, n));
            new ReadOnlySpan<Motion>(snap.Motions, 0, n).CopyTo(new Span<Motion>(world->Motions.Ptr, n));
            if (staticMoved)
            {
                for (int i = 0; i < n; i++)
                    if (bodies[i].IsAlive && !bodies[i].IsDynamic && (bodies[i].Flags & BodyFlags.Kinematic) == 0)
                    {
                        world->SetStaticPose(i, bodies[i].Pose);
                        break;
                    }
            }
            Array.Copy(snap.SlotBody, slotBody, Slots);
            Array.Copy(snap.Disabled, disabled, Slots);
            Array.Copy(snap.SavedFilter, savedFilter, Slots);
            Array.Copy(snap.Inside, inside, inside.Length);
            TimeScalePermille = snap.TimeScale;
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (!OwnsWorld) return;
            world->Dispose();
            NativeMemory.Free(world);
            world = null;
        }
    }

    public sealed class PyHostBridge : IHostBridge
    {
        public readonly PyBridgeState State;
        readonly bool ownsState;

        public PyHostBridge(PyBridgeState state, bool ownsState = false)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            this.ownsState = ownsState;
        }

        public string Name => "py";

        public void Handle(ref BondOp op, uint target) => State.Handle(ref op, target);

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Step(outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public string RestoreRefusal => State.RestoreRefusal;

        public void Dispose()
        {
            if (ownsState) State.Dispose();
        }
    }
}
