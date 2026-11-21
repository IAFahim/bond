using System;
using System.Runtime.CompilerServices;

namespace Bond
{
    /// <summary>
    /// Sets of entities. An sv chunk is 64 rows, so a set is one 64-bit word per chunk:
    /// bit i of word c is slot c * 64 + i. A million entities are 15,625 words (125 KB).
    /// Plain scalar loops on purpose: Burst vectorizes them, and at this size they take microseconds.
    /// </summary>
    public static unsafe class ChunkMask
    {
        public static void Clear(ulong* m, int words) { Mem.Clear(m, (long)words * 8); }

        public static void Fill(ulong* m, int words)
        {
            for (int i = 0; i < words; i++) m[i] = ulong.MaxValue;
        }

        public static void Copy(ulong* dst, ulong* src, int words) { Mem.Copy(dst, src, (long)words * 8); }

        public static void And(ulong* dst, ulong* a, ulong* b, int words)
        {
            for (int i = 0; i < words; i++) dst[i] = a[i] & b[i];
        }

        public static void Or(ulong* dst, ulong* a, ulong* b, int words)
        {
            for (int i = 0; i < words; i++) dst[i] = a[i] | b[i];
        }

        /// <summary>dst = a and not b.</summary>
        public static void AndNot(ulong* dst, ulong* a, ulong* b, int words)
        {
            for (int i = 0; i < words; i++) dst[i] = a[i] & ~b[i];
        }

        public static long Count(ulong* m, int words)
        {
            long n = 0;
            for (int i = 0; i < words; i++) n += Bits.PopCount(m[i]);
            return n;
        }

        public static bool Any(ulong* m, int words)
        {
            ulong acc = 0;
            for (int i = 0; i < words; i++) acc |= m[i];
            return acc != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Set(ulong* m, uint slot) { m[slot >> 6] |= 1UL << (int)(slot & 63); }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Reset(ulong* m, uint slot) { m[slot >> 6] &= ~(1UL << (int)(slot & 63)); }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Test(ulong* m, uint slot) { return (m[slot >> 6] >> (int)(slot & 63) & 1) != 0; }

        /// <summary>Sets every row of a run of chunks. A template fills its own chunks, so this selects a template.</summary>
        public static void SetChunks(ulong* m, int firstChunk, int chunkCount)
        {
            for (int i = 0; i < chunkCount; i++) m[firstChunk + i] = ulong.MaxValue;
        }

        /// <summary>
        /// Visits every member in ascending slot order. That is chunk order, which is sv's fastest load shape.
        /// Returns the number visited.
        /// </summary>
        public static long ForEach<TVisitor>(ulong* m, int words, ref TVisitor visitor) where TVisitor : struct, ISlotVisitor
        {
            long n = 0;
            for (int c = 0; c < words; c++)
            {
                ulong w = m[c];
                uint baseSlot = (uint)c << 6;
                while (w != 0)
                {
                    visitor.Visit(baseSlot + (uint)Bits.Tzcnt(w));
                    w &= w - 1;
                    n++;
                }
            }
            return n;
        }

        /// <summary>One chunk of a 32-bit lane (64 values) against a constant: the rows where "value op rhs" holds.</summary>
        public static ulong FromLane(int* lane64, Cmp op, int rhs)
        {
            ulong m = 0;
            switch (op)
            {
                case Cmp.Lt: for (int i = 0; i < 64; i++) m |= (lane64[i] < rhs ? 1UL : 0UL) << i; break;
                case Cmp.Le: for (int i = 0; i < 64; i++) m |= (lane64[i] <= rhs ? 1UL : 0UL) << i; break;
                case Cmp.Gt: for (int i = 0; i < 64; i++) m |= (lane64[i] > rhs ? 1UL : 0UL) << i; break;
                case Cmp.Ge: for (int i = 0; i < 64; i++) m |= (lane64[i] >= rhs ? 1UL : 0UL) << i; break;
                case Cmp.Eq: for (int i = 0; i < 64; i++) m |= (lane64[i] == rhs ? 1UL : 0UL) << i; break;
                case Cmp.Ne: for (int i = 0; i < 64; i++) m |= (lane64[i] != rhs ? 1UL : 0UL) << i; break;
            }
            return m;
        }
    }

    /// <summary>
    /// A fixed pool of masks with reference counts. A command on a big set carries one mask id instead of
    /// one op per unit. The journal and the ledger hold references, so a mask lives as long as something
    /// that can still be replayed or revoked needs it.
    /// </summary>
    public readonly unsafe struct MaskStore
    {
        struct Header
        {
            public ulong* Words;
            public int* Refs;
            public int Masks, ChunkCount;
        }

        readonly Header* h;

        MaskStore(Header* header) { h = header; }

        public static MaskStore Create(int masks, int chunkCount)
        {
            if (masks < 0 || chunkCount < 0) throw new ArgumentOutOfRangeException(nameof(masks));
            Header* p = (Header*)Mem.Alloc(sizeof(Header));
            p->Masks = masks;
            p->ChunkCount = chunkCount;
            p->Words = (ulong*)Mem.Alloc((long)masks * chunkCount * 8);
            p->Refs = (int*)Mem.Alloc((long)masks * 4);
            return new MaskStore(p);
        }

        public void Dispose()
        {
            if (h == null) return;
            Mem.Free(h->Words);
            Mem.Free(h->Refs);
            Mem.Free(h);
        }

        public bool IsCreated { get { return h != null; } }
        public int ChunkCount { get { return h->ChunkCount; } }
        public int Capacity { get { return h->Masks; } }

        /// <summary>A cleared mask with one reference, or NoMask when the pool is empty.</summary>
        public ushort Acquire()
        {
            for (int i = 0; i < h->Masks; i++)
            {
                if (h->Refs[i] != 0) continue;
                h->Refs[i] = 1;
                ChunkMask.Clear(h->Words + (long)i * h->ChunkCount, h->ChunkCount);
                return (ushort)i;
            }
            return BondIds.NoMask;
        }

        public bool IsLive(ushort id) { return id < h->Masks && h->Refs[id] > 0; }

        public void AddRef(ushort id) { if (IsLive(id)) h->Refs[id]++; }

        public void Release(ushort id) { if (IsLive(id)) h->Refs[id]--; }

        public int RefCount(ushort id) { return id < h->Masks ? h->Refs[id] : 0; }

        public ulong* Words(ushort id) { return h->Words + (long)id * h->ChunkCount; }

        public long Count(ushort id) { return IsLive(id) ? ChunkMask.Count(Words(id), h->ChunkCount) : 0; }

        public int LiveMasks
        {
            get { int n = 0; for (int i = 0; i < h->Masks; i++) if (h->Refs[i] > 0) n++; return n; }
        }
    }
}
