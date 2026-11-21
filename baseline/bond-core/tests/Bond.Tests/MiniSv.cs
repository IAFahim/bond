using System;
using System.Collections.Generic;

namespace Bond.Tests
{
    /// <summary>
    /// TEST ONLY. A toy stand-in for sv, small enough to read in one sitting. It is NOT sv and shares no code
    /// with it. It keeps the laws the Bond relies on:
    ///   - records are summed per (target, value) and applied once, then clamped (order does not matter)
    ///   - stat ops carry a source; RemoveSource runs before Add inside a frame
    ///   - events are levels with enter and stay thresholds; a step reports their edges
    ///   - a step is a pure function of state and inputs; a frame can be rewound
    /// </summary>
    sealed unsafe class MiniSv
    {
        public const int Intrinsics = 8, Stats = 2, Events = 4;
        public const ushort Health = 0, Invisible = 1, Vulnerable = 2, Rage = 3, CanXyz = 4, PosX = 5, PosY = 6, Aura = 7;
        public const ushort StatLaneBase = 16, MaxHealth = 16, MoveSpeed = 17;
        public const ushort EvLowHealth = 0, EvInvisible = 1, EvVulnerable = 2, EvRaging = 3;
        public const byte ChPhysical = 1, ChHealing = 2, ChInvisOn = 3, ChInvisOff = 4, ChVulnOn = 5, ChVulnOff = 6,
                          ChRageOn = 7, ChRageOff = 8, ChXyzOn = 9, ChXyzOff = 10;
        public const byte KindOrder = 1, KindInput = 2;
        public const byte Added = 0, Additive = 1, Multi = 2, Cap = 3;
        public const OpKind HostMoveTo = (OpKind)64, HostAuraOn = (OpKind)65, HostAuraOff = (OpKind)66;

        struct StatOp : IComparable<StatOp>
        {
            public uint Target, Source;
            public ushort Stat;
            public byte Shape;
            public int Amount;

            public int CompareTo(StatOp o)
            {
                int c = Target.CompareTo(o.Target); if (c != 0) return c;
                c = Stat.CompareTo(o.Stat); if (c != 0) return c;
                c = Source.CompareTo(o.Source); if (c != 0) return c;
                c = Shape.CompareTo(o.Shape); if (c != 0) return c;
                return Amount.CompareTo(o.Amount);
            }
        }

        sealed class Snapshot
        {
            public uint Frame = uint.MaxValue;
            public int[] Intrinsic;
            public bool[] Level;
            public StatOp[] Ops;
        }

        public readonly int Count;
        public uint Frame;
        public Edge[] Edges;
        public int EdgeCount;
        public long RecordsSeen, StatOpsSeen, HostOpsSeen;

        readonly int[] intrinsic;
        readonly int[] statBase;
        readonly int[] statValue;
        readonly bool[] level;
        readonly long[] delta;
        List<StatOp> ops = new List<StatOp>();
        readonly List<StatOp> addQueue = new List<StatOp>();
        readonly List<StatOp> removeQueue = new List<StatOp>();
        readonly Snapshot[] ring;

        public MiniSv(int count, int rewindFrames = 128)
        {
            Count = count;
            intrinsic = new int[count * Intrinsics];
            statBase = new int[count * Stats];
            statValue = new int[count * Stats];
            level = new bool[count * Events];
            delta = new long[count * Intrinsics];
            Edges = new Edge[count * Events + 16];
            ring = new Snapshot[rewindFrames];
            for (int i = 0; i < ring.Length; i++) ring[i] = new Snapshot();
            for (int e = 0; e < count; e++)
            {
                statBase[e * Stats + 0] = 100;
                statBase[e * Stats + 1] = 500;
                intrinsic[e * Intrinsics + Health] = 100;
            }
            RecomputeStats();
            Save();
        }

        // ------------------------------------------------------------------ reads

        public int Read(uint slot, ushort lane)
        {
            if (slot >= (uint)Count) return 0;
            if (lane >= StatLaneBase) return lane - StatLaneBase < Stats ? statValue[slot * Stats + (lane - StatLaneBase)] : 0;
            return lane < Intrinsics ? intrinsic[slot * Intrinsics + lane] : 0;
        }

        public bool Level(uint slot, ushort ev) { return slot < (uint)Count && ev < Events && level[slot * Events + ev]; }

        public int TemplateOf(uint slot) { return (int)(slot / 64 % 3); }

        // ------------------------------------------------------------------ inputs of the current frame

        public void Send(uint target, byte channel, int amount, int hits)
        {
            RecordsSeen++;
            if (target >= (uint)Count || amount == 0 || hits <= 0) return;   // dead or malformed: dropped
            long v = (long)amount * hits;
            switch (channel)
            {
                case ChPhysical: delta[target * Intrinsics + Health] -= v; break;
                case ChHealing: delta[target * Intrinsics + Health] += v; break;
                case ChInvisOn: delta[target * Intrinsics + Invisible] += v; break;
                case ChInvisOff: delta[target * Intrinsics + Invisible] -= v; break;
                case ChVulnOn: delta[target * Intrinsics + Vulnerable] += v; break;
                case ChVulnOff: delta[target * Intrinsics + Vulnerable] -= v; break;
                case ChRageOn: delta[target * Intrinsics + Rage] += v; break;
                case ChRageOff: delta[target * Intrinsics + Rage] -= v; break;
                case ChXyzOn: delta[target * Intrinsics + CanXyz] += v; break;
                case ChXyzOff: delta[target * Intrinsics + CanXyz] -= v; break;
            }
        }

        public void StatAdd(uint target, ushort stat, byte shape, int amount, uint source)
        {
            StatOpsSeen++;
            if (target >= (uint)Count || stat >= Stats) return;
            StatOp op; op.Target = target; op.Stat = stat; op.Shape = shape; op.Amount = amount; op.Source = source;
            addQueue.Add(op);
        }

        public void StatRemoveSource(uint target, uint source)
        {
            StatOpsSeen++;
            StatOp op; op.Target = target; op.Stat = 0; op.Shape = 0; op.Amount = 0; op.Source = source;
            removeQueue.Add(op);
        }

        public void Host(ref BondOp op, uint target)
        {
            HostOpsSeen++;
            if (target >= (uint)Count) return;
            if (op.Kind == HostMoveTo) { intrinsic[target * Intrinsics + PosX] = op.Amount; intrinsic[target * Intrinsics + PosY] = op.B; }
            else if (op.Kind == HostAuraOn) intrinsic[target * Intrinsics + Aura] += op.Amount;
            else if (op.Kind == HostAuraOff) intrinsic[target * Intrinsics + Aura] -= op.Amount;
        }

        /// <summary>Routes one Bond op to the world. This is what real glue does with sv, tl and Gi.</summary>
        public void Apply(ref BondOp op, uint target)
        {
            switch (op.Kind)
            {
                case OpKind.Send: Send(target, op.RecordChannel, op.Amount, op.B); break;
                case OpKind.StatAdd: StatAdd(target, op.A, op.Shape, op.Amount, op.Grant); break;
                case OpKind.StatRemoveSource: StatRemoveSource(target, op.Grant); break;
                default: if (op.Kind >= OpKind.HostFirst) Host(ref op, target); break;
            }
        }

        // ------------------------------------------------------------------ the frame

        public void Step()
        {
            // Stats: every RemoveSource first, then every Add. The fold itself sorts, so order never matters.
            foreach (StatOp r in removeQueue) ops.RemoveAll(o => o.Target == r.Target && o.Source == r.Source);
            foreach (StatOp a in addQueue) ops.Add(a);
            removeQueue.Clear();
            addQueue.Clear();
            RecomputeStats();

            // Commit: sum, then clamp once.
            for (int e = 0; e < Count; e++)
            {
                for (int l = 0; l < Intrinsics; l++)
                {
                    int at = e * Intrinsics + l;
                    long v = intrinsic[at] + delta[at];
                    delta[at] = 0;
                    if (l == PosX || l == PosY || l == Aura) { intrinsic[at] = (int)v; continue; }
                    long ceiling = l == Health ? statValue[e * Stats + 0] : int.MaxValue;
                    if (v < 0) v = 0;
                    if (v > ceiling) v = ceiling;
                    intrinsic[at] = (int)v;
                }
            }

            // Events: levels with hysteresis; edges in the order (slot, kind, id).
            EdgeCount = 0;
            for (int e = 0; e < Count; e++)
            {
                long health = intrinsic[e * Intrinsics + Health], max = statValue[e * Stats + 0];
                int start = EdgeCount;
                for (int pass = 0; pass < 2; pass++)       // enters (kind 1) before leaves (kind 2)
                {
                    for (ushort ev = 0; ev < Events; ev++)
                    {
                        bool was = level[e * Events + ev];
                        bool now;
                        switch (ev)
                        {
                            case EvLowHealth: now = was ? health * 100 < 40 * max : health * 100 < 30 * max; break;
                            case EvInvisible: now = intrinsic[e * Intrinsics + Invisible] > 0; break;
                            case EvVulnerable: now = intrinsic[e * Intrinsics + Vulnerable] > 0; break;
                            default: now = intrinsic[e * Intrinsics + Rage] > 0; break;
                        }
                        if (now == was) continue;
                        if (pass == 0 && now) Edges[EdgeCount++] = new Edge(EdgeKind.EventEnter, ev, (uint)e);
                        if (pass == 1 && !now) Edges[EdgeCount++] = new Edge(EdgeKind.EventLeave, ev, (uint)e);
                    }
                }
                for (int i = start; i < EdgeCount; i++)
                    level[e * Events + Edges[i].Id] = Edges[i].Kind == EdgeKind.EventEnter;
            }

            Frame++;
            Save();
        }

        void RecomputeStats()
        {
            ops.Sort();
            for (int e = 0; e < Count; e++)
                for (int st = 0; st < Stats; st++)
                    statValue[e * Stats + st] = statBase[e * Stats + st];
            int i = 0;
            while (i < ops.Count)
            {
                int j = i;
                long added = 0, additive = 0, cap = long.MaxValue;
                while (j < ops.Count && ops[j].Target == ops[i].Target && ops[j].Stat == ops[i].Stat)
                {
                    if (ops[j].Shape == Added) added += ops[j].Amount;
                    else if (ops[j].Shape == Additive) additive += ops[j].Amount;
                    else if (ops[j].Shape == Cap) cap = Math.Min(cap, ops[j].Amount);
                    j++;
                }
                long v = statBase[ops[i].Target * Stats + ops[i].Stat] + added;
                v = v * (10000 + additive) / 10000;
                for (int k = i; k < j; k++) if (ops[k].Shape == Multi) v = v * (10000 + ops[k].Amount) / 10000;
                if (v > cap) v = cap;
                if (v > int.MaxValue) v = int.MaxValue;
                if (v < int.MinValue) v = int.MinValue;
                statValue[ops[i].Target * Stats + ops[i].Stat] = (int)v;
                i = j;
            }
        }

        // ------------------------------------------------------------------ rewind and digest

        void Save()
        {
            Snapshot s = ring[Frame % (uint)ring.Length];
            s.Frame = Frame;
            s.Intrinsic = (int[])intrinsic.Clone();
            s.Level = (bool[])level.Clone();
            s.Ops = ops.ToArray();
        }

        /// <summary>Back to the start of a frame (before any input of that frame).</summary>
        public bool Rewind(uint frame)
        {
            Snapshot s = ring[frame % (uint)ring.Length];
            if (s.Frame != frame) return false;
            Array.Copy(s.Intrinsic, intrinsic, intrinsic.Length);
            Array.Copy(s.Level, level, level.Length);
            ops = new List<StatOp>(s.Ops);
            Array.Clear(delta, 0, delta.Length);
            addQueue.Clear();
            removeQueue.Clear();
            RecomputeStats();
            Frame = frame;
            EdgeCount = 0;
            return true;
        }

        public ulong Digest()
        {
            ulong h = Hash64.Offset;
            for (int i = 0; i < intrinsic.Length; i++) h = Hash64.Mix(h ^ (uint)intrinsic[i]);
            for (int i = 0; i < statValue.Length; i++) h = Hash64.Mix(h ^ (uint)statValue[i]);
            for (int i = 0; i < level.Length; i++) h = Hash64.Mix(h ^ (level[i] ? 1UL : 0UL));
            ops.Sort();
            foreach (StatOp o in ops)
                h = Hash64.Mix(h ^ ((ulong)o.Target << 32 | o.Source) ^ ((ulong)o.Stat << 40 | (ulong)o.Shape << 32 | (uint)o.Amount));
            return h;
        }

        public int ActiveStatOps { get { return ops.Count; } }
    }

    /// <summary>The op sink a real host would write against sv. Here it writes into the toy world.</summary>
    unsafe struct SvSink : IOpSink
    {
        public MiniSv World;
        public long Ops, MaskedTargets;
        public uint LastMaskedSlot;
        public bool MaskedInOrder;

        public SvSink(MiniSv world) { World = world; Ops = 0; MaskedTargets = 0; LastMaskedSlot = 0; MaskedInOrder = true; }

        public void Op(ref BondOp op)
        {
            Ops++;
            World.Apply(ref op, op.Target);
        }

        public void MaskedOp(ref BondOp op, ulong* words, int chunkCount)
        {
            Ops++;
            bool first = true;
            for (int c = 0; c < chunkCount; c++)
            {
                ulong w = words[c];
                while (w != 0)
                {
                    uint slot = ((uint)c << 6) + (uint)Bits.Tzcnt(w);
                    w &= w - 1;
                    if (!first && slot <= LastMaskedSlot) MaskedInOrder = false;
                    first = false;
                    LastMaskedSlot = slot;
                    MaskedTargets++;
                    World.Apply(ref op, slot);
                }
            }
        }
    }

    struct SvReader : IStateReader
    {
        public MiniSv World;
        public SvReader(MiniSv world) { World = world; }
        public int Read(uint slot, ushort lane) { return World.Read(slot, lane); }
        public bool Level(uint slot, ushort eventId) { return World.Level(slot, eventId); }
        public int TemplateOf(uint slot) { return World.TemplateOf(slot); }
    }
}
