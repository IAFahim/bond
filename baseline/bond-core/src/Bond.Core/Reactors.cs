using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    /// <summary>
    /// Reactor definitions and the set that is switched on.
    ///
    /// A reactor is one guarded transition: an edge comes in, levels guard it, verbs go out. It has no
    /// loops and no memory. Definitions are immutable. Arming one is a grant in the ledger, so a reactor
    /// can expire, be undone, and rewinds with everything else.
    ///
    /// The armed set is indexed by edge (kind, id). Inside one edge the armed reactors are kept sorted by
    /// grant id, so the order they fire in never depends on the order they were armed in.
    /// </summary>
    public readonly unsafe struct Reactors
    {
        [StructLayout(LayoutKind.Sequential)]
        struct ArmEntry
        {
            public uint Grant;
            public uint Key;
            public int Def;
            public int Next;
            public uint Fired;   // frame + 1 of the last fire of a Once reactor
        }

        struct Header
        {
            public ReactorDef* Defs;
            public int* DefArms;       // -1: free slot. Otherwise the number of arms that use the definition.
            public ArmEntry* Arms;
            public int* Heads;
            public int DefCapacity, ArmCapacity, ArmFree, ArmCount, HeadMask;
            public fixed int KindCount[(int)EdgeKind.Count];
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
            Mem.Free(h);
        }

        public bool IsCreated { get { return h != null; } }
        public int ArmedCount { get { return h->ArmCount; } }
        public int DefCapacity { get { return h->DefCapacity; } }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint KeyOf(EdgeKind kind, ushort id) { return ((uint)kind << 16) | id; }


        // ---------------------------------------------------------------------------------
        //  Definitions
        // ---------------------------------------------------------------------------------

        /// <summary>Checks the shape of a definition. Verbs are checked by the loop, which owns the tables.</summary>
        public static bool IsWellFormed(ref ReactorDef d)
        {
            if (d.Edge == EdgeKind.None || d.Edge >= EdgeKind.Count) return false;
            if (d.Class > ClassKind.Holds) return false;
            if (d.CondCount > 4 || d.EffectCount < 1 || d.EffectCount > 4) return false;
            fixed (Cond* c = &d.C0)
            {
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
            }
            fixed (Effect* e = &d.E0)
            {
                for (int i = 0; i < d.EffectCount; i++)
                    if (e[i].To > EffectTo.Other) return false;
            }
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

        public ReactorDef* Def(int id) { return h->Defs + id; }

        /// <summary>Frees a definition that nothing arms. The caller must also know no tombstone refers to it.</summary>
        public bool Undefine(int id)
        {
            if (!IsDefined(id) || h->DefArms[id] != 0) return false;
            h->DefArms[id] = -1;
            return true;
        }

        // ---------------------------------------------------------------------------------
        //  The armed set
        // ---------------------------------------------------------------------------------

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
            h->KindCount[(int)d->Edge]++;
            return true;
        }

        public bool Disarm(int def, uint grant)
        {
            if (!IsDefined(def)) return false;
            ReactorDef* d = h->Defs + def;
            int bucket = (int)(Hash64.Mix(KeyOf(d->Edge, d->EdgeId)) & (ulong)h->HeadMask);
            int prev = -1, cur = h->Heads[bucket];
            while (cur >= 0 && h->Arms[cur].Grant != grant) { prev = cur; cur = h->Arms[cur].Next; }
            if (cur < 0) return false;
            if (prev < 0) h->Heads[bucket] = h->Arms[cur].Next; else h->Arms[prev].Next = h->Arms[cur].Next;
            h->Arms[cur].Next = h->ArmFree;
            h->ArmFree = cur;
            h->ArmCount--;
            h->DefArms[def]--;
            h->KindCount[(int)d->Edge]--;
            return true;
        }

        public void DisarmAll()
        {
            for (int i = 0; i < h->ArmCapacity; i++) h->Arms[i].Next = i + 1 < h->ArmCapacity ? i + 1 : -1;
            h->ArmFree = 0;
            h->ArmCount = 0;
            Mem.Fill(h->Heads, h->HeadMask + 1, -1);
            for (int i = 0; i < h->DefCapacity; i++) if (h->DefArms[i] > 0) h->DefArms[i] = 0;
            for (int i = 0; i < (int)EdgeKind.Count; i++) h->KindCount[i] = 0;
        }

        /// <summary>True when at least one armed reactor listens to this kind of edge.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Listens(EdgeKind kind) { return h->KindCount[(int)kind] != 0; }

        /// <summary>First armed reactor in the bucket of a key, or -1. Walk with NextArm and filter with ArmKey.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int FirstArm(uint key) { return h->Heads[(int)(Hash64.Mix(key) & (ulong)h->HeadMask)]; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextArm(int arm) { return h->Arms[arm].Next; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint ArmKey(int arm) { return h->Arms[arm].Key; }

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

        /// <summary>Forgets the marks of one frame (used when an Observe call is rolled back).</summary>
        public void ClearFired(uint frame)
        {
            for (int i = 0; i < h->ArmCapacity; i++) if (h->Arms[i].Fired == frame + 1) h->Arms[i].Fired = 0;
        }

        public int ArmDef(int arm) { return h->Arms[arm].Def; }

        // ---------------------------------------------------------------------------------
        //  Conditions. Exact integer math: 32-bit values times 32-bit factors fit in 64 bits.
        // ---------------------------------------------------------------------------------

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
            Cond* c = &d->C0;
            for (int i = 0; i < d->CondCount; i++)
                if (!Test(ref c[i], slot, ref reader)) return false;
            return true;
        }
    }
}
