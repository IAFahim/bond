using System;
using System.Runtime.CompilerServices;

namespace Bond
{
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

        public static void SetChunks(ulong* m, int firstChunk, int chunkCount)
        {
            for (int i = 0; i < chunkCount; i++) m[firstChunk + i] = ulong.MaxValue;
        }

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
