using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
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
                uint kind = e->Kind;
                if (kind == ContactKind.Stay) continue;
                uint a = (uint)e->BodyA, b = (uint)e->BodyB;
                if ((a | b) >= (uint)linkCount && (a >= (uint)linkCount || b >= (uint)linkCount)) continue;
                ulong la = *(ulong*)(links + a);
                ulong lb = *(ulong*)(links + b);
                uint slotA = (uint)la, slotB = (uint)lb;
                uint tagA = (uint)(la >> 32) & 0xffff, tagB = (uint)(lb >> 32) & 0xffff;
                bool toA = slotA != BondIds.NoSlot && tagB != PyLink.NoTag;
                bool toB = slotB != BondIds.NoSlot && tagA != PyLink.NoTag;
                if (!(toA | toB)) continue;
                if (cursor + 2 > room)
                {
                    CollectionsMarshal.SetCount(edges, cursor);
                    edges.EnsureCapacity(cursor + 2 > 8 ? (cursor + 2) * 2 : 16);
                    CollectionsMarshal.SetCount(edges, edges.Capacity);
                    dst = ref MemoryMarshal.GetReference(CollectionsMarshal.AsSpan(edges));
                    room = edges.Count;
                }
                ulong head = (ulong)(8u + ((uint)e->IsTrigger << 1) + (kind >> 1)) << 48;
                if (toA) Write(ref Unsafe.Add(ref dst, cursor++), slotA, slotB, head | ((ulong)tagB << 32));
                if (toB) Write(ref Unsafe.Add(ref dst, cursor++), slotB, slotA, head | ((ulong)tagA << 32));
            }
            CollectionsMarshal.SetCount(edges, cursor);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Write(ref Edge edge, uint slot, uint other, ulong idKind)
        {
            ref byte p = ref Unsafe.As<Edge, byte>(ref edge);
            Unsafe.WriteUnaligned(ref p, ((ulong)other << 32) | slot);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref p, 8), (uint)(idKind >> 32));
        }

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

    public unsafe sealed class PyBridgeState : IDisposable
    {
        public readonly int Slots;
        public readonly int MaxAnchors;
        public readonly int SnapshotWindow;
        public readonly bool OwnsWorld;
        public bool DrivesWorld;
        public int TimeScalePermille { get; private set; }
        public int IgnoredOps { get; private set; }

        PyWorld* world;
        readonly int* slotBody;
        readonly Pose* anchors;
        PyLink* links;
        int linkCapacity;
        int triggerMaterial = -1;
        readonly Frame[] frames;
        int staticEpoch;
        bool disposed;

        sealed class Frame
        {
            public uint Number;
            public bool Valid;
            public int Bodies;
            public int Joints;
            public int Warm;
            public int Touching;
            public long Tick;
            public int TimeScale;
            public int StaticEpoch;
            public byte* Data;
            public nuint Capacity;
        }

        public PyWorld* World => world;
        public int LinkCount => linkCapacity;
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
            slotBody = (int*)NativeMemory.AlignedAlloc((nuint)slots * sizeof(int), 64);
            new Span<int>(slotBody, slots).Fill(-1);
            anchors = (Pose*)NativeMemory.AlignedAlloc((nuint)maxAnchors * (nuint)sizeof(Pose), 64);
            new Span<Pose>(anchors, maxAnchors).Fill(Pose.Identity);
            GrowLinks(Math.Max(64, bodyCapacity));
            frames = new Frame[snapshotWindow];
            for (int i = 0; i < snapshotWindow; i++) frames[i] = new Frame();
        }

        public static PyBridgeState WithOwnWorld(int capacity = 1024, int slots = 256, int maxAnchors = 64, int snapshotWindow = 64)
        {
            var w = (PyWorld*)NativeMemory.AlignedAlloc((nuint)sizeof(PyWorld), 64);
            *w = PyWorld.Create(capacity);
            try
            {
                return new PyBridgeState(w, true, slots, maxAnchors, snapshotWindow, capacity);
            }
            catch
            {
                w->Dispose();
                NativeMemory.AlignedFree(w);
                throw;
            }
        }

        void GrowLinks(int need)
        {
            if (need <= linkCapacity) return;
            int cap = Math.Max(need, linkCapacity * 2);
            var next = (PyLink*)NativeMemory.AlignedAlloc((nuint)cap * (nuint)sizeof(PyLink), 64);
            if (linkCapacity > 0) Buffer.MemoryCopy(links, next, (long)cap * sizeof(PyLink), (long)linkCapacity * sizeof(PyLink));
            new Span<PyLink>(next + linkCapacity, cap - linkCapacity).Fill(PyLink.None);
            if (links != null) NativeMemory.AlignedFree(links);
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
            float dv = amount * m.InvMass;
            if (axis == 0) m.Linear.x += dv;
            else if (axis == 1) m.Linear.y += dv;
            else m.Linear.z += dv;
        }

        void SetEnabled(int body, bool enable)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            if (enable)
            {
                b.BaseMode &= ~Modes.NoCollide;
                b.Mode &= ~Modes.NoCollide;
            }
            else
            {
                b.BaseMode |= Modes.NoCollide;
                b.Mode |= Modes.NoCollide;
            }
        }

        void SetLayer(int body, uint bit, bool on)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            b.BaseFilter.BelongsTo = on ? b.BaseFilter.BelongsTo | bit : b.BaseFilter.BelongsTo & ~bit;
            b.Filter.BelongsTo = on ? b.Filter.BelongsTo | bit : b.Filter.BelongsTo & ~bit;
        }

        void SetJoint(int joint, bool closed)
        {
            ref Joint j = ref world->Joints.Ptr[joint];
            j.Enabled = closed ? (byte)1 : (byte)0;
            if (closed) j.Broken = 0;
        }

        void Teleport(int body, Pose pose)
        {
            ref Body b = ref world->Bodies.Ptr[body];
            if (!b.IsDynamic && (b.Flags & BodyFlags.Kinematic) == 0)
            {
                world->SetStaticPose(body, pose);
                staticEpoch++;
                return;
            }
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
                world->Step();
            }
            PyEdges.Translate(world->Events.Ptr, world->Events.Length, links, linkCapacity, outEdges);
        }

        public void CaptureSnapshot(uint frame)
        {
            if (disposed) return;
            Frame f = frames[frame % (uint)SnapshotWindow];
            int n = world->Bodies.Length;
            int j = world->Joints.Length;
            int w = world->WarmContacts.Length;
            int t = world->Touching.Length;
            nuint bytes = (nuint)n * (nuint)(sizeof(Body) + sizeof(Motion)) + (nuint)j * (nuint)sizeof(Joint) + (nuint)w * (nuint)sizeof(WarmContact) + (nuint)t * (nuint)sizeof(TouchPair);
            if (bytes > f.Capacity)
            {
                nuint cap = f.Capacity == 0 ? bytes : bytes + (bytes >> 3);
                if (f.Data != null) NativeMemory.AlignedFree(f.Data);
                f.Data = (byte*)NativeMemory.AlignedAlloc(cap, 64);
                f.Capacity = cap;
            }
            byte* p = f.Data;
            p = Put(p, world->Bodies.Ptr, n);
            p = Put(p, world->Motions.Ptr, n);
            p = Put(p, world->Joints.Ptr, j);
            p = Put(p, world->WarmContacts.Ptr, w);
            Put(p, world->Touching.Ptr, t);
            f.Bodies = n;
            f.Joints = j;
            f.Warm = w;
            f.Touching = t;
            f.Tick = world->Tick;
            f.TimeScale = TimeScalePermille;
            f.StaticEpoch = staticEpoch;
            f.Number = frame;
            f.Valid = true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static byte* Put<T>(byte* p, T* src, int count) where T : unmanaged
        {
            uint bytes = (uint)(count * sizeof(T));
            Unsafe.CopyBlockUnaligned(p, src, bytes);
            return p + bytes;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static byte* Take<T>(byte* p, ref Buf<T> dst, int count) where T : unmanaged
        {
            dst.Resize(count);
            uint bytes = (uint)(count * sizeof(T));
            Unsafe.CopyBlockUnaligned(dst.Ptr, p, bytes);
            return p + bytes;
        }

        public bool CanRestore(uint frame)
        {
            if (disposed) return false;
            Frame f = frames[frame % (uint)SnapshotWindow];
            if (!f.Valid || f.Number != frame || f.Bodies != world->Bodies.Length) return false;
            var now = world->Bodies.Ptr;
            var then = (Body*)f.Data;
            for (int i = 0; i < f.Bodies; i++)
                if (((now[i].Flags ^ then[i].Flags) & BodyFlags.Alive) != 0) return false;
            return true;
        }

        public string RestoreRefusal => "py (bodies were added or removed since the snapshot)";

        public bool RestoreSnapshot(uint frame)
        {
            if (!CanRestore(frame)) return false;
            Frame f = frames[frame % (uint)SnapshotWindow];
            byte* p = f.Data;
            p = Take(p, ref world->Bodies, f.Bodies);
            p = Take(p, ref world->Motions, f.Bodies);
            p = Take(p, ref world->Joints, f.Joints);
            p = Take(p, ref world->WarmContacts, f.Warm);
            Take(p, ref world->Touching, f.Touching);
            world->Pushes.Clear();
            world->Events.Clear();
            world->Tick = f.Tick;
            if (f.StaticEpoch != staticEpoch)
            {
                var bodies = world->Bodies.Ptr;
                for (int i = 0; i < f.Bodies; i++)
                    if (bodies[i].IsAlive && !bodies[i].IsDynamic)
                    {
                        world->SetStaticPose(i, bodies[i].Pose);
                        break;
                    }
                staticEpoch = f.StaticEpoch;
            }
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
                    NativeMemory.AlignedFree(frames[i].Data);
                    frames[i].Data = null;
                }
            NativeMemory.AlignedFree(slotBody);
            NativeMemory.AlignedFree(anchors);
            NativeMemory.AlignedFree(links);
            links = null;
            if (!OwnsWorld) return;
            world->Dispose();
            NativeMemory.AlignedFree(world);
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
