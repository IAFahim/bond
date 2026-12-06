using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    /// <summary>
    /// Reactor definitions and the set that is switched on.
    /// A reactor is one guarded transition: an edge comes in, levels guard it, verbs go out. It has no
    /// loops and no memory. Definitions are immutable. Arming one is a grant in the ledger, so a reactor
    /// can expire, be undone, and rewinds with everything else.
    /// The armed set is indexed by edge (kind, id) with a direct cache-line-packed HotArm table
    /// for id &lt; 256 and a per-kind/per-id bitmask so edge misses skip in 1-2 cycles with zero hashing.
    /// </summary>
    public readonly unsafe struct Reactors
    {
        public const int DirectEdgeKinds = (int)EdgeKind.Count;
        public const int DirectEdgeIds = 256;
        const int DirectTableEntries = DirectEdgeKinds * DirectEdgeIds;

        [StructLayout(LayoutKind.Sequential)]
        struct ArmEntry
        {
            public uint Grant;
            public uint Key;
            public int Def;
            public int Next;
            public uint Fired;     // frame + 1 of the last fire of a Once reactor
        }

        [StructLayout(LayoutKind.Sequential, Size = 48)]
        public struct HotArm
        {
            public int Arm;        // index in Arms
            public int Def;        // index in Defs
            public uint ClassArg;
            public ClassKind Class;
            public byte CondCount;
            public ReactorFlags Flags;
            public Cond C0;
            public Cond C1;
        }

        struct Header
        {
            public ReactorDef* Defs;
            public int* DefArms;       // -1: free slot. Otherwise the number of arms that use the definition.
            public ArmEntry* Arms;
            public int* Heads;
            public HotArm* Hot;
            public int* DirectStart;
            public ushort* DirectCount;
            public int DefCapacity, ArmCapacity, ArmFree, ArmCount, HeadMask, HotCount;
            public byte ActiveKindMask;
            public byte HotDirty;
            public fixed int KindCount[(int)EdgeKind.Count];
            public fixed int HeldEndCount[(int)EdgeKind.Count];
            public fixed ulong EdgeBits[DirectEdgeKinds * 4];
            public fixed ushort OverflowCount[DirectEdgeKinds];
        }

        readonly Header* h;
        Reactors(Header* header) { h = header; }

        public static Reactors Create(int definitions, int arms)
        {
            if (definitions < 1) definitions = 1;
            if (arms < 1) arms = 1;
            Header* p = (Header*)Mem.Alloc(sizeof(Header));
            p->DefCapacity = definitions;
            p->ArmCapacity = arms;
            p->Defs = (ReactorDef*)Mem.Alloc((long)definitions * sizeof(ReactorDef));
            p->DefArms = (int*)Mem.Alloc((long)definitions * 4);
            Mem.Fill(p->DefArms, definitions, -1);
            p->Arms = (ArmEntry*)Mem.Alloc((long)arms * sizeof(ArmEntry));
            int heads = Bits.CeilPow2(arms * 2);
            p->HeadMask = heads - 1;
            p->Heads = (int*)Mem.Alloc((long)heads * 4);
            p->Hot = (HotArm*)Mem.Alloc((long)arms * sizeof(HotArm));
            p->DirectStart = (int*)Mem.Alloc((long)DirectTableEntries * 4);
            p->DirectCount = (ushort*)Mem.Alloc((long)DirectTableEntries * 2);
            Reactors r = new Reactors(p);
            r.DisarmAll();
            return r;
        }

        public void Dispose()
        {
            if (h == null) return;
            Mem.Free(h->Defs);
            Mem.Free(h->DefArms);
            Mem.Free(h->Arms);
            Mem.Free(h->Heads);
            Mem.Free(h->Hot);
            Mem.Free(h->DirectStart);
            Mem.Free(h->DirectCount);
            Mem.Free(h);
        }

        public bool IsCreated { get { return h != null; } }
        public int ArmedCount { get { return h->ArmCount; } }
        public int DefCapacity { get { return h->DefCapacity; } }
        public byte KindMask { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return h->ActiveKindMask; } }
        internal bool ListensForHeldEnd(EdgeKind kind) => h->HeldEndCount[(int)kind] != 0;
        public ulong* EdgeBitsPtr { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return h->EdgeBits; } }
        public int* DirectStartPtr { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return h->DirectStart; } }
        public ushort* DirectCountPtr { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return h->DirectCount; } }
        public HotArm* HotPtr { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return h->Hot; } }
        public ushort* OverflowCountPtr { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return h->OverflowCount; } }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint KeyOf(EdgeKind kind, ushort id) { return ((uint)kind << 16) | id; }

        // ---------- Definitions ----------

        /// <summary>Checks the shape of a definition. Verbs are checked by the loop, which owns the tables.</summary>
        public static bool IsWellFormed(ref ReactorDef d)
        {
            if (d.Edge == EdgeKind.None || d.Edge >= EdgeKind.Count) return false;
            if (d.Class > ClassKind.Holds) return false;
            if ((d.Flags & ReactorFlags.Held) != 0 && RuleForm.EndOf(d.Edge) == EdgeKind.None) return false;
            if (d.CondCount > 4 || d.EffectCount < 1 || d.EffectCount > 4) return false;
            fixed (Cond* c = &d.C0)
                for (int i = 0; i < d.CondCount; i++)
                {
                    if (c[i].Op > Cmp.Ne) return false;
                    switch (c[i].Form)
                    {
                        case CondForm.ValueConst: break;
                        case CondForm.ValueRatio: if (c[i].Den <= 0) return false; break;
                        case CondForm.Level: break;
                        default: return false;
                    }
                }
            fixed (Effect* e = &d.E0)
                for (int i = 0; i < d.EffectCount; i++)
                    if (e[i].To > EffectTo.Other) return false;
            return true;
        }

        /// <summary>Stores a definition and returns its id, or -1 (malformed, or no room).</summary>
        public int Define(ref ReactorDef def)
        {
            if (!IsWellFormed(ref def)) return -1;
            for (int i = 0; i < h->DefCapacity; i++)
            {
                if (h->DefArms[i] >= 0) continue;
                h->Defs[i] = def;
                h->DefArms[i] = 0;
                return i;
            }
            return -1;
        }

        /// <summary>Stores a definition under a given id (a replica uses the id the issuer chose).</summary>
        public bool DefineAt(int id, ref ReactorDef def)
        {
            if ((uint)id >= (uint)h->DefCapacity || h->DefArms[id] >= 0 || !IsWellFormed(ref def)) return false;
            h->Defs[id] = def;
            h->DefArms[id] = 0;
            return true;
        }

        public bool IsDefined(int id) { return (uint)id < (uint)h->DefCapacity && h->DefArms[id] >= 0; }

        /// <summary>The id of a stored definition with the same bytes, or -1.</summary>
        public int Find(ref ReactorDef def)
        {
            fixed (ReactorDef* wanted = &def)
            {
                for (int i = 0; i < h->DefCapacity; i++)
                {
                    if (h->DefArms[i] < 0) continue;
                    byte* a = (byte*)(h->Defs + i), b = (byte*)wanted;
                    int k = 0;
                    while (k < sizeof(ReactorDef) && a[k] == b[k]) k++;
                    if (k == sizeof(ReactorDef)) return i;
                }
            }
            return -1;
        }
        public ReactorDef* Def(int id) { return h->Defs + id; }

        /// <summary>Frees a definition that nothing arms. The caller must also know no tombstone refers to it.</summary>
        public bool Undefine(int id)
        {
            if (!IsDefined(id) || h->DefArms[id] != 0) return false;
            h->DefArms[id] = -1;
            return true;
        }

        // ---------- The armed set ----------

        public bool Arm(int def, uint grant)
        {
            if (!IsDefined(def) || h->ArmFree < 0) return false;
            ReactorDef* d = h->Defs + def;
            uint key = KeyOf(d->Edge, d->EdgeId);
            int bucket = (int)(Hash64.Mix(key) & (ulong)h->HeadMask);
            int prev = -1, cur = h->Heads[bucket];
            while (cur >= 0 && h->Arms[cur].Grant < grant) { prev = cur; cur = h->Arms[cur].Next; }
            if (cur >= 0 && h->Arms[cur].Grant == grant) return false;
            int a = h->ArmFree;
            h->ArmFree = h->Arms[a].Next;
            h->Arms[a].Grant = grant;
            h->Arms[a].Key = key;
            h->Arms[a].Def = def;
            h->Arms[a].Fired = 0;
            h->Arms[a].Next = cur;
            if (prev < 0) h->Heads[bucket] = a; else h->Arms[prev].Next = a;
            h->ArmCount++;
            h->DefArms[def]++;
            int kind = (int)d->Edge;
            h->KindCount[kind]++;
            if ((d->Flags & ReactorFlags.Held) != 0) h->HeldEndCount[(int)RuleForm.EndOf(d->Edge)]++;
            h->ActiveKindMask |= (byte)(1 << kind);
            if (d->EdgeId < DirectEdgeIds)
            {
                int slot = (kind << 2) + (d->EdgeId >> 6);
                h->EdgeBits[slot] |= 1UL << (d->EdgeId & 63);
            }
            else
            {
                h->OverflowCount[kind]++;
            }
            h->HotDirty = 1;
            return true;
        }

        public bool Disarm(int def, uint grant)
        {
            if (!IsDefined(def)) return false;
            ReactorDef* d = h->Defs + def;
            uint key = KeyOf(d->Edge, d->EdgeId);
            int bucket = (int)(Hash64.Mix(key) & (ulong)h->HeadMask);
            int prev = -1, cur = h->Heads[bucket];
            while (cur >= 0 && h->Arms[cur].Grant != grant) { prev = cur; cur = h->Arms[cur].Next; }
            if (cur < 0) return false;
            if (prev < 0) h->Heads[bucket] = h->Arms[cur].Next; else h->Arms[prev].Next = h->Arms[cur].Next;
            h->Arms[cur].Next = h->ArmFree;
            h->ArmFree = cur;
            h->ArmCount--;
            h->DefArms[def]--;
            int kind = (int)d->Edge;
            if ((d->Flags & ReactorFlags.Held) != 0) h->HeldEndCount[(int)RuleForm.EndOf(d->Edge)]--;
            if (--h->KindCount[kind] == 0)
                h->ActiveKindMask &= (byte)~(1 << kind);
            if (d->EdgeId < DirectEdgeIds)
            {
                bool any = false;
                for (int a = h->Heads[bucket]; a >= 0; a = h->Arms[a].Next)
                    if (h->Arms[a].Key == key) { any = true; break; }
                if (!any)
                {
                    int slot = (kind << 2) + (d->EdgeId >> 6);
                    h->EdgeBits[slot] &= ~(1UL << (d->EdgeId & 63));
                }
            }
            else
            {
                h->OverflowCount[kind]--;
            }
            h->HotDirty = 1;
            return true;
        }

        public void DisarmAll()
        {
            for (int i = 0; i < h->ArmCapacity; i++) h->Arms[i].Next = i + 1 < h->ArmCapacity ? i + 1 : -1;
            Mem.Fill(h->Heads, h->HeadMask + 1, -1);
            for (int i = 0; i < h->DefCapacity; i++) if (h->DefArms[i] > 0) h->DefArms[i] = 0;
            for (int i = 0; i < (int)EdgeKind.Count; i++)
            {
                h->KindCount[i] = 0;
                h->HeldEndCount[i] = 0;
                h->OverflowCount[i] = 0;
                h->EdgeBits[i * 4 + 0] = 0;
                h->EdgeBits[i * 4 + 1] = 0;
                h->EdgeBits[i * 4 + 2] = 0;
                h->EdgeBits[i * 4 + 3] = 0;
            }
            h->ActiveKindMask = 0;
            h->HotCount = 0;
            h->HotDirty = 0;
            h->ArmFree = 0;
            h->ArmCount = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EnsureHot()
        {
            if (h->HotDirty != 0) RebuildHot();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void RebuildHot()
        {
            h->HotDirty = 0;
            int pos = 0;
            byte kindMask = h->ActiveKindMask;
            while (kindMask != 0)
            {
                int kind = Bits.Tzcnt((ulong)kindMask);
                kindMask &= (byte)(kindMask - 1);
                int baseSlot = kind << 2;
                int directBase = kind << 8;
                for (int w = 0; w < 4; w++)
                {
                    ulong bits = h->EdgeBits[baseSlot + w];
                    while (bits != 0)
                    {
                        int id = (w << 6) + Bits.Tzcnt(bits);
                        bits &= bits - 1;
                        uint key = KeyOf((EdgeKind)kind, (ushort)id);
                        int start = pos;
                        for (int arm = FirstArm(key); arm >= 0; arm = NextArm(arm))
                        {
                            if (ArmKey(arm) != key) continue;
                            int defIdx = h->Arms[arm].Def;
                            ReactorDef* d = h->Defs + defIdx;
                            HotArm* dst = h->Hot + pos++;
                            dst->Arm = arm;
                            dst->Def = defIdx;
                            dst->ClassArg = d->ClassArg;
                            dst->Class = d->Class;
                            dst->CondCount = d->CondCount;
                            dst->Flags = d->Flags;
                            dst->C0 = d->C0;
                            dst->C1 = d->C1;
                        }
                        h->DirectStart[directBase + id] = start;
                        h->DirectCount[directBase + id] = (ushort)(pos - start);
                    }
                }
            }
            h->HotCount = pos;
        }

        /// <summary>True when at least one armed reactor listens to this kind of edge.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Listens(EdgeKind kind) { return h->KindCount[(int)kind] != 0 || ListensForHeldEnd(kind); }

        /// <summary>First armed reactor in the bucket of a key, or -1. Walk with NextArm and filter with ArmKey.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int FirstArm(uint key) { return h->Heads[(int)(Hash64.Mix(key) & (ulong)h->HeadMask)]; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextArm(int arm) { return h->Arms[arm].Next; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint ArmKey(int arm) { return h->Arms[arm].Key; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint ArmGrant(int arm) { return h->Arms[arm].Grant; }

        /// <summary>
        /// For a Once reactor: true the first time in a frame, false after. Its close is scheduled for the
        /// next frame, so without this mark two edges in one frame would both fire.
        /// </summary>
        public bool MarkFired(int arm, uint frame)
        {
            if (h->Arms[arm].Fired == frame + 1) return false;
            h->Arms[arm].Fired = frame + 1;
            return true;
        }

        /// <summary>Forgets the marks of one frame (used when an observe call is rolled back).</summary>
        public void ClearFired(uint frame)
        {
            for (int i = 0; i < h->ArmCapacity; i++) if (h->Arms[i].Fired == frame + 1) h->Arms[i].Fired = 0;
        }

        public int ArmDef(int arm) { return h->Arms[arm].Def; }

        // ---------- Conditions. Exact integer math: 32-bit values times 32-bit factors fit in 64 bits. ----------

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Compare(long left, Cmp op, long right)
        {
            switch (op)
            {
                case Cmp.Lt: return left < right;
                case Cmp.Le: return left <= right;
                case Cmp.Gt: return left > right;
                case Cmp.Ge: return left >= right;
                case Cmp.Eq: return left == right;
                default: return left != right;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Test<TReader>(ref Cond c, uint slot, ref TReader reader) where TReader : struct, IStateReader
        {
            switch (c.Form)
            {
                case CondForm.ValueConst:
                    return Compare(reader.Read(slot, c.A), c.Op, c.Num);
                case CondForm.ValueRatio:
                    return Compare((long)reader.Read(slot, c.A) * c.Den, c.Op, (long)c.Num * reader.Read(slot, c.B));
                case CondForm.Level:
                    return reader.Level(slot, c.A) == (c.Num != 0);
                default:
                    return false;
            }
        }

        /// <summary>Does this definition fire for this slot? Class first, then every condition.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Matches<TReader>(ReactorDef* d, uint slot, ref TReader reader) where TReader : struct, IStateReader
        {
            switch (d->Class)
            {
                case ClassKind.Any: break;
                case ClassKind.Unit: if (slot != d->ClassArg) return false; break;
                case ClassKind.Template: if ((uint)reader.TemplateOf(slot) != d->ClassArg) return false; break;
                case ClassKind.Holds: if (reader.Read(slot, (ushort)d->ClassArg) <= 0) return false; break;
                default: return false;
            }
            if (d->CondCount == 0) return true;
            if (!Test(ref d->C0, slot, ref reader)) return false;
            if (d->CondCount == 1) return true;
            if (!Test(ref d->C1, slot, ref reader)) return false;
            if (d->CondCount == 2) return true;
            Cond* c = &d->C0;
            if (!Test(ref c[2], slot, ref reader)) return false;
            if (d->CondCount == 4 && !Test(ref c[3], slot, ref reader)) return false;
            return true;
        }

        /// <summary>Matches from packed 48-byte HotArm without touching Defs[] unless CondCount &gt; 2.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MatchesHot<TReader>(HotArm* hot, uint slot, ref TReader reader) where TReader : struct, IStateReader
        {
            switch (hot->Class)
            {
                case ClassKind.Any: break;
                case ClassKind.Unit: if (slot != hot->ClassArg) return false; break;
                case ClassKind.Template: if ((uint)reader.TemplateOf(slot) != hot->ClassArg) return false; break;
                case ClassKind.Holds: if (reader.Read(slot, (ushort)hot->ClassArg) <= 0) return false; break;
                default: return false;
            }
            int conds = hot->CondCount;
            if (conds == 0) return true;
            if (!Test(ref hot->C0, slot, ref reader)) return false;
            if (conds == 1) return true;
            if (!Test(ref hot->C1, slot, ref reader)) return false;
            if (conds == 2) return true;
            ReactorDef* d = h->Defs + hot->Def;
            Cond* c = &d->C0;
            if (!Test(ref c[2], slot, ref reader)) return false;
            if (conds == 4 && !Test(ref c[3], slot, ref reader)) return false;
            return true;
        }
    }
}
