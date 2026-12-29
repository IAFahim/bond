using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
using System.Runtime.Intrinsics.X86;
#endif
using Bond;
using Py;
using PyWorld = global::Py.World;

namespace Sv.Bond
{
    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 8)]
    public struct PyLink
    {
        public const ushort NoTag = 0xffff;

        public uint Slot;
        public ushort Tag;
        public ushort Reserved;

        public static PyLink None => new PyLink { Slot = BondIds.NoSlot, Tag = NoTag };
    }

    public static unsafe class PyEdges
    {
#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
        const int Lookahead = 16;

        [SkipLocalsInit]
        public static void Translate(ContactEvent* events, int count, PyLink* links, int linkCount, List<Edge> edges)
        {
            int cursor = edges.Count;
            CollectionsMarshal.SetCount(edges, edges.Capacity);
            ref Edge dst = ref MemoryMarshal.GetReference(CollectionsMarshal.AsSpan(edges));
            int room = edges.Count;
            int ahead = count - Lookahead;
            for (int i = 0; i < count; i++)
            {
                ContactEvent* e = events + i;
                if (Sse.IsSupported && i < ahead)
                {
                    uint far = (uint)e[Lookahead].BodyB;
                    if (far < (uint)linkCount) Sse.Prefetch0(links + far);
                }
                if (e->Kind == ContactKind.Stay) continue;
                if (cursor + 2 > room)
                {
                    CollectionsMarshal.SetCount(edges, cursor);
                    edges.EnsureCapacity(cursor + 2 > 8 ? (cursor + 2) * 2 : 16);
                    CollectionsMarshal.SetCount(edges, edges.Capacity);
                    dst = ref MemoryMarshal.GetReference(CollectionsMarshal.AsSpan(edges));
                    room = edges.Count;
                }
                cursor = Emit(e, links, linkCount, ref dst, cursor);
            }
            CollectionsMarshal.SetCount(edges, cursor);
        }

        [SkipLocalsInit]
        public static void Translate(ContactEvent* events, int* index, int count, PyLink* links, int linkCount, List<Edge> edges)
        {
            int cursor = edges.Count;
            CollectionsMarshal.SetCount(edges, edges.Capacity);
            ref Edge dst = ref MemoryMarshal.GetReference(CollectionsMarshal.AsSpan(edges));
            int room = edges.Count;
            int ahead = count - Lookahead;
            int near = count - Lookahead / 2;
            for (int k = 0; k < count; k++)
            {
                if (Sse.IsSupported)
                {
                    if (k < ahead) Sse.Prefetch0(events + index[k + Lookahead]);
                    if (k < near)
                    {
                        uint far = (uint)events[index[k + Lookahead / 2]].BodyB;
                        if (far < (uint)linkCount) Sse.Prefetch0(links + far);
                    }
                }
                if (cursor + 2 > room)
                {
                    CollectionsMarshal.SetCount(edges, cursor);
                    edges.EnsureCapacity(cursor + 2 > 8 ? (cursor + 2) * 2 : 16);
                    CollectionsMarshal.SetCount(edges, edges.Capacity);
                    dst = ref MemoryMarshal.GetReference(CollectionsMarshal.AsSpan(edges));
                    room = edges.Count;
                }
                cursor = Emit(events + index[k], links, linkCount, ref dst, cursor);
            }
            CollectionsMarshal.SetCount(edges, cursor);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int Emit(ContactEvent* e, PyLink* links, int linkCount, ref Edge dst, int cursor)
        {
            uint a = (uint)e->BodyA, b = (uint)e->BodyB;
            if ((a | b) >= (uint)linkCount && (a >= (uint)linkCount || b >= (uint)linkCount)) return cursor;
            ulong la = *(ulong*)(links + a);
            ulong lb = *(ulong*)(links + b);
            uint slotA = (uint)la, slotB = (uint)lb;
            uint tagA = (uint)(la >> 32) & 0xffff, tagB = (uint)(lb >> 32) & 0xffff;
            bool toA = slotA != BondIds.NoSlot && tagB != PyLink.NoTag;
            bool toB = slotB != BondIds.NoSlot && tagA != PyLink.NoTag;
            if (!(toA | toB)) return cursor;
            ulong head = (ulong)(8u + ((uint)e->IsTrigger << 1) + ((uint)e->Kind >> 1)) << 48;
            if (toA) Write(ref Unsafe.Add(ref dst, cursor++), slotA, slotB, head | ((ulong)tagB << 32));
            if (toB) Write(ref Unsafe.Add(ref dst, cursor++), slotB, slotA, head | ((ulong)tagA << 32));
            return cursor;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Write(ref Edge edge, uint slot, uint other, ulong idKind)
        {
            ref byte p = ref Unsafe.As<Edge, byte>(ref edge);
            Unsafe.WriteUnaligned(ref p, ((ulong)other << 32) | slot);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref p, 8), (uint)(idKind >> 32));
        }
#else
        public static void Translate(ContactEvent* events, int count, PyLink* links, int linkCount, List<Edge> edges)
        {
            for (int i = 0; i < count; i++) Emit(events + i, links, linkCount, edges);
        }

        public static void Translate(ContactEvent* events, int* index, int count, PyLink* links, int linkCount, List<Edge> edges)
        {
            for (int k = 0; k < count; k++) Emit(events + index[k], links, linkCount, edges);
        }

        static void Emit(ContactEvent* e, PyLink* links, int linkCount, List<Edge> edges)
        {
            if (e->Kind != ContactKind.Enter && e->Kind != ContactKind.Leave) return;
            if ((uint)e->BodyA >= (uint)linkCount || (uint)e->BodyB >= (uint)linkCount) return;
            PyLink a = links[e->BodyA], b = links[e->BodyB];
            bool enter = e->Kind == ContactKind.Enter;
            EdgeKind kind = e->IsTrigger != 0
                ? enter ? EdgeKind.TriggerEnter : EdgeKind.TriggerLeave
                : enter ? EdgeKind.ContactEnter : EdgeKind.ContactLeave;
            if (a.Slot != BondIds.NoSlot && b.Tag != PyLink.NoTag) edges.Add(new Edge(kind, b.Tag, a.Slot, b.Slot));
            if (b.Slot != BondIds.NoSlot && a.Tag != PyLink.NoTag) edges.Add(new Edge(kind, a.Tag, b.Slot, a.Slot));
        }
#endif

        public static void TranslateSlow(ContactEvent* events, int count, int* slotBody, int slots, ushort* tags, int tagCount, List<Edge> edges)
        {
            for (int i = 0; i < count; i++)
            {
                ContactEvent e = events[i];
                if (e.Kind != ContactKind.Enter && e.Kind != ContactKind.Leave) continue;
                bool enter = e.Kind == ContactKind.Enter;
                EdgeKind kind = e.IsTrigger != 0
                    ? enter ? EdgeKind.TriggerEnter : EdgeKind.TriggerLeave
                    : enter ? EdgeKind.ContactEnter : EdgeKind.ContactLeave;
                uint sa = SlotOf(e.BodyA, slotBody, slots);
                uint sb = SlotOf(e.BodyB, slotBody, slots);
                ushort ta = e.BodyA < tagCount ? tags[e.BodyA] : PyLink.NoTag;
                ushort tb = e.BodyB < tagCount ? tags[e.BodyB] : PyLink.NoTag;
                if (sa != BondIds.NoSlot && tb != PyLink.NoTag) edges.Add(new Edge(kind, tb, sa, sb));
                if (sb != BondIds.NoSlot && ta != PyLink.NoTag) edges.Add(new Edge(kind, ta, sb, sa));
            }
        }

        static uint SlotOf(int body, int* slotBody, int slots)
        {
            uint found = BondIds.NoSlot;
            for (int s = 0; s < slots; s++)
                if (slotBody[s] == body) found = (uint)s;
            return found;
        }
    }

    static unsafe class PyBridgeMemory
    {
#if NET8_0_OR_GREATER && !UNITY_5_3_OR_NEWER
        public static void* Alloc(nuint bytes, nuint alignment) => NativeMemory.AlignedAlloc(bytes, alignment);

        public static void Free(void* block) => NativeMemory.AlignedFree(block);
#else
        public static void* Alloc(nuint bytes, nuint alignment) => PyMemory.Alloc((long)bytes, (int)alignment);

        public static void Free(void* block) => PyMemory.Free(block);
#endif
    }

    public unsafe sealed class PyBridgeState : IDisposable
    {
        public readonly int Slots;
        public readonly int MaxAnchors;
        public readonly int SnapshotWindow;
        public readonly bool OwnsWorld;
        public bool DrivesWorld;
        public int Workers = 1;
        public int TimeScalePermille { get; private set; }
        public int IgnoredOps { get; private set; }

        PyWorld* world;
        readonly int* slotBody;
        readonly Pose* anchors;
        PyLink* links;
        int linkCapacity;
        int triggerMaterial = -1;
        readonly Frame[] frames;
        bool disposed;

        sealed class Frame
        {
            public uint Number;
            public bool Valid;
            public int TimeScale;
            public byte* Data;
            public nuint Capacity;
        }

        public PyWorld* World => world;
        public int LinkCount => linkCapacity;
        public PyLink* LinkTable => links;
        public int* SlotBodies => slotBody;

        public PyBridgeState(PyWorld* world, int slots = 256, int maxAnchors = 64, int snapshotWindow = 64, int bodyCapacity = 1024)
            : this(world, false, slots, maxAnchors, snapshotWindow, bodyCapacity)
        {
        }

        PyBridgeState(PyWorld* world, bool ownsWorld, int slots, int maxAnchors, int snapshotWindow, int bodyCapacity)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (slots <= 0) throw new ArgumentOutOfRangeException(nameof(slots));
            if (maxAnchors <= 0) throw new ArgumentOutOfRangeException(nameof(maxAnchors));
            if (snapshotWindow <= 0) throw new ArgumentOutOfRangeException(nameof(snapshotWindow));
            this.world = world;
            OwnsWorld = ownsWorld;
            DrivesWorld = true;
            Slots = slots;
            MaxAnchors = maxAnchors;
            SnapshotWindow = snapshotWindow;
            TimeScalePermille = 1000;
            slotBody = (int*)PyBridgeMemory.Alloc((nuint)slots * sizeof(int), 64);
            new Span<int>(slotBody, slots).Fill(-1);
            anchors = (Pose*)PyBridgeMemory.Alloc((nuint)maxAnchors * (nuint)sizeof(Pose), 64);
            new Span<Pose>(anchors, maxAnchors).Fill(Pose.Identity);
            GrowLinks(Math.Max(64, bodyCapacity));
            frames = new Frame[snapshotWindow];
            for (int i = 0; i < snapshotWindow; i++) frames[i] = new Frame();
        }

        public static PyBridgeState WithOwnWorld(int capacity = 1024, int slots = 256, int maxAnchors = 64, int snapshotWindow = 64)
        {
            var w = (PyWorld*)PyBridgeMemory.Alloc((nuint)sizeof(PyWorld), 64);
            *w = PyWorld.Create(capacity);
            try
            {
                return new PyBridgeState(w, true, slots, maxAnchors, snapshotWindow, capacity);
            }
            catch
            {
                w->Dispose();
                PyBridgeMemory.Free(w);
                throw;
            }
        }

        void GrowLinks(int need)
        {
            if (need <= linkCapacity) return;
            int cap = Math.Max(need, linkCapacity * 2);
            var next = (PyLink*)PyBridgeMemory.Alloc((nuint)cap * (nuint)sizeof(PyLink), 64);
            if (linkCapacity > 0) Buffer.MemoryCopy(links, next, (long)cap * sizeof(PyLink), (long)linkCapacity * sizeof(PyLink));
            new Span<PyLink>(next + linkCapacity, cap - linkCapacity).Fill(PyLink.None);
            if (links != null) PyBridgeMemory.Free(links);
            links = next;
            linkCapacity = cap;
        }

        bool IsBody(int body) => (uint)body < (uint)world->Bodies.Length && world->Bodies.Ptr[body].IsAlive;

        public void BindSlot(uint slot, int body)
        {
            if (slot >= (uint)Slots) return;
            int old = slotBody[slot];
            if (old >= 0 && old < linkCapacity && links[old].Slot == slot) links[old].Slot = BondIds.NoSlot;
            if (!IsBody(body))
            {
                slotBody[slot] = -1;
                return;
            }
            GrowLinks(body + 1);
            uint prior = links[body].Slot;
            if (prior != BondIds.NoSlot && prior != slot) slotBody[prior] = -1;
            links[body].Slot = slot;
            slotBody[slot] = body;
        }

        public int BodyOf(uint slot)
        {
            if (slot >= (uint)Slots) return -1;
            int body = slotBody[slot];
            return IsBody(body) ? body : -1;
        }

        public PyLink LinkOf(int body) => (uint)body < (uint)linkCapacity ? links[body] : PyLink.None;

        public bool IsDisabled(uint slot)
        {
            int body = BodyOf(slot);
            return body >= 0 && (world->Bodies.Ptr[body].BaseMode & Modes.NoCollide) != 0;
        }

        public void SetAnchor(ushort anchor, Pose pose)
        {
            if (anchor < MaxAnchors) anchors[anchor] = pose;
        }

        public bool SetTouch(int body, ushort id)
        {
            if (!IsBody(body) || id == PyLink.NoTag) return false;
            GrowLinks(body + 1);
            links[body].Tag = id;
            world->Bodies.Ptr[body].Flags |= BodyFlags.ReportContacts;
            return true;
        }

        public bool AddTrigger(int body, ushort id)
        {
            if (!IsBody(body) || id == PyLink.NoTag) return false;
            GrowLinks(body + 1);
            links[body].Tag = id;
            ref Body b = ref world->Bodies.Ptr[body];
            b.Flags |= BodyFlags.ReportTriggers;
            if (world->Materials.Ptr[b.Material].Response != CollisionResponse.RaiseTriggerEvents)
            {
                if (triggerMaterial < 0)
                {
                    var m = Material.Default;
                    m.Response = CollisionResponse.RaiseTriggerEvents;
                    triggerMaterial = world->AddMaterial(m);
                }
                b.Material = (ushort)triggerMaterial;
            }
            return true;
        }

        public void Handle(ref BondOp op, uint target)
        {
            byte kind = (byte)op.Kind;
            if (!BondPorts.IsPy(kind) || disposed) return;
            bool undo = (op.Flags & OpFlags.Undo) != 0;
            switch (kind)
            {
                case BondPorts.PyImpulse:
                {
                    int body = BodyOf(target);
                    if (body >= 0 && !undo) Impulse(body, op.A, op.Amount / 1000f);
                    break;
                }
                case BondPorts.PySetEnable:
                {
                    int body = BodyOf(target);
                    if (body >= 0) SetEnabled(body, (op.Amount != 0) != undo);
                    break;
                }
                case BondPorts.PySetLayer:
                {
                    int body = BodyOf(target);
                    if (body >= 0 && op.A < 32) SetLayer(body, 1u << op.A, (op.Amount != 0) != undo);
                    break;
                }
                case BondPorts.PyJointOpen:
                case BondPorts.PyJointClose:
                    if (op.A < world->Joints.Length) SetJoint(op.A, (kind == BondPorts.PyJointClose) != undo);
                    else IgnoredOps++;
                    break;
                case BondPorts.PySetTimeScale:
                    TimeScalePermille = undo ? 1000 : Math.Max(0, op.Amount);
                    break;
                case BondPorts.PyTeleport:
                {
                    int body = BodyOf(target);
                    if (body >= 0 && !undo && op.A < MaxAnchors) Teleport(body, anchors[op.A]);
                    break;
                }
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
            world->Wake(body);
            float dv = amount * m.InvMass;
            if (axis == 0) m.Linear.x += dv;
            else if (axis == 1) m.Linear.y += dv;
            else m.Linear.z += dv;
        }

        void SetEnabled(int body, bool enable)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            uint mode = enable ? b.BaseMode & ~Modes.NoCollide : b.BaseMode | Modes.NoCollide;
            if (mode == b.BaseMode) return;
            world->Wake(body);
            b.BaseMode = mode;
            b.Mode = enable ? b.Mode & ~Modes.NoCollide : b.Mode | Modes.NoCollide;
            world->MarkSpansDirty();
        }

        void SetLayer(int body, uint bit, bool on)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            uint belongs = on ? b.BaseFilter.BelongsTo | bit : b.BaseFilter.BelongsTo & ~bit;
            if (belongs == b.BaseFilter.BelongsTo) return;
            world->Wake(body);
            b.BaseFilter.BelongsTo = belongs;
            b.Filter.BelongsTo = on ? b.Filter.BelongsTo | bit : b.Filter.BelongsTo & ~bit;
            world->MarkSpansDirty();
        }

        void SetJoint(int joint, bool closed)
        {
            ref Joint j = ref world->Joints.Ptr[joint];
            world->Wake(j.BodyA);
            world->Wake(j.BodyB);
            j.Enabled = closed ? (byte)1 : (byte)0;
            if (closed) j.Broken = 0;
        }

        void Teleport(int body, Pose pose)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            if (!b.IsDynamic && (b.Flags & BodyFlags.Kinematic) == 0)
            {
                world->SetStaticPose(body, pose);
                return;
            }
            world->Wake(body);
            b.Pose = pose;
            ref Motion m = ref world->Motions.Ptr[body];
            m.Linear = default;
            m.Angular = default;
        }

        public void Step(float deltaTime, List<Edge> outEdges)
        {
            if (disposed) return;
            if (DrivesWorld)
            {
                if (TimeScalePermille == 0 || !(deltaTime > 0f)) return;
                world->FixedDelta = TimeScalePermille == 1000 ? deltaTime : deltaTime * (TimeScalePermille / 1000f);
                world->Step(Workers);
            }
            int changes = world->Transitions.Length, events = world->Events.Length;
            if (changes * 2 < events) PyEdges.Translate(world->Events.Ptr, world->Transitions.Ptr, changes, links, linkCapacity, outEdges);
            else PyEdges.Translate(world->Events.Ptr, events, links, linkCapacity, outEdges);
        }

        public void CaptureSnapshot(uint frame)
        {
            if (disposed) return;
            Frame f = frames[frame % (uint)SnapshotWindow];
            nuint bytes = (nuint)world->SnapshotSize;
            if (bytes > f.Capacity)
            {
                nuint cap = f.Capacity == 0 ? bytes : bytes + (bytes >> 3);
                if (f.Data != null) PyBridgeMemory.Free(f.Data);
                f.Data = (byte*)PyBridgeMemory.Alloc(cap, 64);
                f.Capacity = cap;
            }
            world->Capture(f.Data);
            f.TimeScale = TimeScalePermille;
            f.Number = frame;
            f.Valid = true;
        }

        public bool CanRestore(uint frame)
        {
            if (disposed) return false;
            Frame f = frames[frame % (uint)SnapshotWindow];
            return f.Valid && f.Number == frame;
        }

        public string RestoreRefusal => "py (no snapshot of that frame in the window)";

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame)) return false;
            Frame f = frames[frame % (uint)SnapshotWindow];
            world->Restore(f.Data, Workers);
            TimeScalePermille = f.TimeScale;
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = 0; i < frames.Length; i++)
                if (frames[i].Data != null)
                {
                    PyBridgeMemory.Free(frames[i].Data);
                    frames[i].Data = null;
                }
            PyBridgeMemory.Free(slotBody);
            PyBridgeMemory.Free(anchors);
            PyBridgeMemory.Free(links);
            links = null;
            if (!OwnsWorld) return;
            world->Dispose();
            PyBridgeMemory.Free(world);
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

        public bool Takes(byte kind) => kind >= BondPorts.PyImpulse && kind <= BondPorts.PyTeleport;

        public void Handle(ref BondOp op, uint target) => State.Handle(ref op, target);

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Step(deltaTime, outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public string RestoreRefusal => State.RestoreRefusal;

        public void Dispose()
        {
            if (ownsState) State.Dispose();
        }
    }
}
