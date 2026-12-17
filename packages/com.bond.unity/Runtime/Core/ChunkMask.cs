using System;
using System.Runtime.CompilerServices;
#if NET10_0_OR_GREATER && !BOND_PORTABLE
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
#endif

namespace Bond
{
    /// <summary>
    /// Sets of entities. An sv chunk is 64 rows, so a set is one 64-bit word per chunk:
    /// bit i of word c is slot c * 64 + i. A Million entities are 15,625 words (125 KB).
    /// Vectorized on .NET 10 (AVX-512 / AVX2), 4x unrolled scalar on netstandard2.1 / Burst / BOND_PORTABLE.
    /// </summary>
    public static unsafe class ChunkMask
    {
        public static void Clear(ulong* m, int words) { Mem.Clear(m, (long)words * 8); }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static void Fill(ulong* m, int words)
        {
            int i = 0;
#if NET10_0_OR_GREATER && !BOND_PORTABLE
            if (Avx2.IsSupported && words >= 8)
            {
                Vector256<ulong> ones = Vector256<ulong>.AllBitsSet;
                for (; i <= words - 8; i += 8)
                {
                    Vector256.Store(ones, m + i);
                    Vector256.Store(ones, m + i + 4);
                }
            }
            else if (AdvSimd.IsSupported && words >= 8)
            {
                Vector128<ulong> ones = Vector128<ulong>.AllBitsSet;
                for (; i <= words - 8; i += 8)
                {
                    Vector128.Store(ones, m + i);
                    Vector128.Store(ones, m + i + 2);
                    Vector128.Store(ones, m + i + 4);
                    Vector128.Store(ones, m + i + 6);
                }
            }
#endif
            for (; i <= words - 4; i += 4)
            {
                m[i] = ulong.MaxValue;
                m[i + 1] = ulong.MaxValue;
                m[i + 2] = ulong.MaxValue;
                m[i + 3] = ulong.MaxValue;
            }
            for (; i < words; i++) m[i] = ulong.MaxValue;
        }

        public static void Copy(ulong* dst, ulong* src, int words) { Mem.Copy(dst, src, (long)words * 8); }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static void And(ulong* dst, ulong* a, ulong* b, int words)
        {
            int i = 0;
#if NET10_0_OR_GREATER && !BOND_PORTABLE
            if (Avx2.IsSupported && words >= 16)
            {
                for (; i <= words - 16; i += 16)
                {
                    Vector256.Store(Vector256.Load(a + i) & Vector256.Load(b + i), dst + i);
                    Vector256.Store(Vector256.Load(a + i + 4) & Vector256.Load(b + i + 4), dst + i + 4);
                    Vector256.Store(Vector256.Load(a + i + 8) & Vector256.Load(b + i + 8), dst + i + 8);
                    Vector256.Store(Vector256.Load(a + i + 12) & Vector256.Load(b + i + 12), dst + i + 12);
                }
            }
            else if (AdvSimd.IsSupported && words >= 8)
            {
                for (; i <= words - 8; i += 8)
                {
                    Vector128.Store(Vector128.Load(a + i) & Vector128.Load(b + i), dst + i);
                    Vector128.Store(Vector128.Load(a + i + 2) & Vector128.Load(b + i + 2), dst + i + 2);
                    Vector128.Store(Vector128.Load(a + i + 4) & Vector128.Load(b + i + 4), dst + i + 4);
                    Vector128.Store(Vector128.Load(a + i + 6) & Vector128.Load(b + i + 6), dst + i + 6);
                }
            }
#endif
            for (; i <= words - 4; i += 4)
            {
                dst[i] = a[i] & b[i];
                dst[i + 1] = a[i + 1] & b[i + 1];
                dst[i + 2] = a[i + 2] & b[i + 2];
                dst[i + 3] = a[i + 3] & b[i + 3];
            }
            for (; i < words; i++) dst[i] = a[i] & b[i];
        }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static void Or(ulong* dst, ulong* a, ulong* b, int words)
        {
            int i = 0;
#if NET10_0_OR_GREATER && !BOND_PORTABLE
            if (Avx2.IsSupported && words >= 16)
            {
                for (; i <= words - 16; i += 16)
                {
                    Vector256.Store(Vector256.Load(a + i) | Vector256.Load(b + i), dst + i);
                    Vector256.Store(Vector256.Load(a + i + 4) | Vector256.Load(b + i + 4), dst + i + 4);
                    Vector256.Store(Vector256.Load(a + i + 8) | Vector256.Load(b + i + 8), dst + i + 8);
                    Vector256.Store(Vector256.Load(a + i + 12) | Vector256.Load(b + i + 12), dst + i + 12);
                }
            }
            else if (AdvSimd.IsSupported && words >= 8)
            {
                for (; i <= words - 8; i += 8)
                {
                    Vector128.Store(Vector128.Load(a + i) | Vector128.Load(b + i), dst + i);
                    Vector128.Store(Vector128.Load(a + i + 2) | Vector128.Load(b + i + 2), dst + i + 2);
                    Vector128.Store(Vector128.Load(a + i + 4) | Vector128.Load(b + i + 4), dst + i + 4);
                    Vector128.Store(Vector128.Load(a + i + 6) | Vector128.Load(b + i + 6), dst + i + 6);
                }
            }
#endif
            for (; i <= words - 4; i += 4)
            {
                dst[i] = a[i] | b[i];
                dst[i + 1] = a[i + 1] | b[i + 1];
                dst[i + 2] = a[i + 2] | b[i + 2];
                dst[i + 3] = a[i + 3] | b[i + 3];
            }
            for (; i < words; i++) dst[i] = a[i] | b[i];
        }

        /// <summary>dst = a and not b.</summary>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static void AndNot(ulong* dst, ulong* a, ulong* b, int words)
        {
            int i = 0;
#if NET10_0_OR_GREATER && !BOND_PORTABLE
            if (Avx2.IsSupported && words >= 16)
            {
                for (; i <= words - 16; i += 16)
                {
                    Vector256.Store(Avx2.AndNot(Vector256.Load(b + i), Vector256.Load(a + i)), dst + i);
                    Vector256.Store(Avx2.AndNot(Vector256.Load(b + i + 4), Vector256.Load(a + i + 4)), dst + i + 4);
                    Vector256.Store(Avx2.AndNot(Vector256.Load(b + i + 8), Vector256.Load(a + i + 8)), dst + i + 8);
                    Vector256.Store(Avx2.AndNot(Vector256.Load(b + i + 12), Vector256.Load(a + i + 12)), dst + i + 12);
                }
            }
            else if (AdvSimd.IsSupported && words >= 8)
            {
                for (; i <= words - 8; i += 8)
                {
                    Vector128.Store(AdvSimd.BitwiseClear(Vector128.Load(a + i), Vector128.Load(b + i)), dst + i);
                    Vector128.Store(AdvSimd.BitwiseClear(Vector128.Load(a + i + 2), Vector128.Load(b + i + 2)), dst + i + 2);
                    Vector128.Store(AdvSimd.BitwiseClear(Vector128.Load(a + i + 4), Vector128.Load(b + i + 4)), dst + i + 4);
                    Vector128.Store(AdvSimd.BitwiseClear(Vector128.Load(a + i + 6), Vector128.Load(b + i + 6)), dst + i + 6);
                }
            }
#endif
            for (; i <= words - 4; i += 4)
            {
                dst[i] = a[i] & ~b[i];
                dst[i + 1] = a[i + 1] & ~b[i + 1];
                dst[i + 2] = a[i + 2] & ~b[i + 2];
                dst[i + 3] = a[i + 3] & ~b[i + 3];
            }
            for (; i < words; i++) dst[i] = a[i] & ~b[i];
        }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static bool Any(ulong* m, int words)
        {
            int i = 0;
#if NET10_0_OR_GREATER && !BOND_PORTABLE
            if (Avx2.IsSupported && words >= 16)
            {
                for (; i <= words - 16; i += 16)
                {
                    Vector256<ulong> acc = (Vector256.Load(m + i) | Vector256.Load(m + i + 4))
                        | (Vector256.Load(m + i + 8) | Vector256.Load(m + i + 12));
                    if (!Vector256.EqualsAll(acc, Vector256<ulong>.Zero)) return true;
                }
            }
            else if (AdvSimd.Arm64.IsSupported && words >= 8)
            {
                for (; i <= words - 8; i += 8)
                {
                    Vector128<ulong> acc = (Vector128.Load(m + i) | Vector128.Load(m + i + 2))
                        | (Vector128.Load(m + i + 4) | Vector128.Load(m + i + 6));
                    if (AdvSimd.Arm64.MaxAcross(acc.AsUInt32()).ToScalar() != 0) return true;
                }
            }
#endif
            for (; i < words; i++)
                if (m[i] != 0) return true;
            return false;
        }

#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static long Count(ulong* m, int words)
        {
            long a0 = 0, a1 = 0, a2 = 0, a3 = 0, a4 = 0, a5 = 0, a6 = 0, a7 = 0;
            int i = 0;
#if NET10_0_OR_GREATER && !BOND_PORTABLE
            if (AdvSimd.Arm64.IsSupported && words >= 8)
            {
                byte* bp = (byte*)m;
                int byteEnd = words * 8;
                int b = 0;
                while (b <= byteEnd - 16)
                {
                    int chunks = Math.Min(30, (byteEnd - b) >> 4);
                    Vector128<byte> acc = AdvSimd.PopCount(Vector128.Load(bp + b));
                    for (int c = 1; c < chunks; c++)
                        acc += AdvSimd.PopCount(Vector128.Load(bp + b + c * 16));
                    Vector128<ushort> s16 = AdvSimd.AddPairwiseWidening(acc);
                    Vector128<uint> s32 = AdvSimd.AddPairwiseWidening(s16);
                    Vector128<ulong> s64 = AdvSimd.AddPairwiseWidening(s32);
                    a0 += (long)(s64.GetElement(0) + s64.GetElement(1));
                    b += chunks * 16;
                }
                i = b >> 3;
                for (; i < words; i++) a0 += Bits.PopCount(m[i]);
                return a0;
            }
#endif
            for (; i <= words - 8; i += 8)
            {
                a0 += Bits.PopCount(m[i]);
                a1 += Bits.PopCount(m[i + 1]);
                a2 += Bits.PopCount(m[i + 2]);
                a3 += Bits.PopCount(m[i + 3]);
                a4 += Bits.PopCount(m[i + 4]);
                a5 += Bits.PopCount(m[i + 5]);
                a6 += Bits.PopCount(m[i + 6]);
                a7 += Bits.PopCount(m[i + 7]);
            }
            for (; i < words; i++) a0 += Bits.PopCount(m[i]);
            return a0 + a1 + a2 + a3 + a4 + a5 + a6 + a7;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Set(ulong* m, uint slot) { m[slot >> 6] |= 1UL << (int)(slot & 63); }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Test(ulong* m, uint slot) { return (m[slot >> 6] & (1UL << (int)(slot & 63))) != 0; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Reset(ulong* m, uint slot) { m[slot >> 6] &= ~(1UL << (int)(slot & 63)); }

        /// <summary>Sets every row of a run of chunks. A template fills its own chunks, so this selects a template.</summary>
        public static void SetChunks(ulong* m, int firstChunk, int chunkCount)
        {
            for (int i = 0; i < chunkCount; i++) m[firstChunk + i] = ulong.MaxValue;
        }

        /// <summary>
        /// Visits every member in ascending slot order. That is chunk order, which is sv's fastest load shape.
        /// Returns the number visited.
        /// </summary>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static long ForEach<TVisitor>(ulong* m, int words, ref TVisitor visitor) where TVisitor : struct, ISlotVisitor
        {
            long n = 0;
            for (int c = 0; c < words; c++)
            {
                ulong w = m[c];
                if (w == 0) continue;
                uint baseSlot = (uint)c << 6;
                if (w == ulong.MaxValue)
                {
                    n += 64;
                    for (uint i = 0; i < 64; i++)
                        visitor.Visit(baseSlot + i);
                    continue;
                }
                n += Bits.PopCount(w);
                while (w != 0)
                {
                    visitor.Visit(baseSlot + (uint)Bits.Tzcnt(w));
                    w &= w - 1;
                }
            }
            return n;
        }

        /// <summary>One chunk of a 32-bit lane (64 values) against a constant: the rows where "value op rhs" holds.</summary>
#if NET5_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
#endif
        public static ulong FromLane(int* lane64, Cmp op, int rhs)
        {
#if NET10_0_OR_GREATER && !BOND_PORTABLE
            if (Avx2.IsSupported)
            {
                Vector256<int> vr = Vector256.Create(rhs);
                Vector256<int> v0 = Vector256.Load(lane64);
                Vector256<int> v1 = Vector256.Load(lane64 + 8);
                Vector256<int> v2 = Vector256.Load(lane64 + 16);
                Vector256<int> v3 = Vector256.Load(lane64 + 24);
                Vector256<int> v4 = Vector256.Load(lane64 + 32);
                Vector256<int> v5 = Vector256.Load(lane64 + 40);
                Vector256<int> v6 = Vector256.Load(lane64 + 48);
                Vector256<int> v7 = Vector256.Load(lane64 + 56);
                ulong m;
                switch (op)
                {
                    case Cmp.Gt:
                    case Cmp.Le:
                        m = (ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v0, vr).AsSingle())
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v1, vr).AsSingle()) << 8)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v2, vr).AsSingle()) << 16)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v3, vr).AsSingle()) << 24)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v4, vr).AsSingle()) << 32)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v5, vr).AsSingle()) << 40)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v6, vr).AsSingle()) << 48)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(v7, vr).AsSingle()) << 56);
                        return op == Cmp.Le ? ~m : m;
                    case Cmp.Lt:
                    case Cmp.Ge:
                        m = (ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v0).AsSingle())
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v1).AsSingle()) << 8)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v2).AsSingle()) << 16)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v3).AsSingle()) << 24)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v4).AsSingle()) << 32)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v5).AsSingle()) << 40)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v6).AsSingle()) << 48)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareGreaterThan(vr, v7).AsSingle()) << 56);
                        return op == Cmp.Ge ? ~m : m;
                    case Cmp.Eq:
                    case Cmp.Ne:
                        m = (ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v0, vr).AsSingle())
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v1, vr).AsSingle()) << 8)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v2, vr).AsSingle()) << 16)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v3, vr).AsSingle()) << 24)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v4, vr).AsSingle()) << 32)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v5, vr).AsSingle()) << 40)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v6, vr).AsSingle()) << 48)
                          | ((ulong)(uint)Avx2.MoveMask(Avx2.CompareEqual(v7, vr).AsSingle()) << 56);
                        return op == Cmp.Ne ? ~m : m;
                }
            }
            else if (AdvSimd.Arm64.IsSupported && BitConverter.IsLittleEndian)
            {
                Vector128<int> vr = Vector128.Create(rhs);
                Vector128<byte> w = Vector128.Create(0x8040201008040201UL).AsByte();
                ulong m0 = Pack16(lane64, vr, op, w);
                ulong m1 = Pack16(lane64 + 16, vr, op, w);
                ulong m2 = Pack16(lane64 + 32, vr, op, w);
                ulong m3 = Pack16(lane64 + 48, vr, op, w);
                ulong m = m0 | (m1 << 16) | (m2 << 32) | (m3 << 48);
                return op == Cmp.Le || op == Cmp.Ge || op == Cmp.Ne ? ~m : m;
            }
#endif
            ulong res = 0;
            switch (op)
            {
                case Cmp.Lt: for (int i = 0; i < 64; i++) res |= (lane64[i] < rhs ? 1UL : 0UL) << i; break;
                case Cmp.Le: for (int i = 0; i < 64; i++) res |= (lane64[i] <= rhs ? 1UL : 0UL) << i; break;
                case Cmp.Gt: for (int i = 0; i < 64; i++) res |= (lane64[i] > rhs ? 1UL : 0UL) << i; break;
                case Cmp.Ge: for (int i = 0; i < 64; i++) res |= (lane64[i] >= rhs ? 1UL : 0UL) << i; break;
                case Cmp.Eq: for (int i = 0; i < 64; i++) res |= (lane64[i] == rhs ? 1UL : 0UL) << i; break;
                case Cmp.Ne: for (int i = 0; i < 64; i++) res |= (lane64[i] != rhs ? 1UL : 0UL) << i; break;
            }
            return res;
        }
#if NET10_0_OR_GREATER && !BOND_PORTABLE
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static ulong Pack16(int* p, Vector128<int> vr, Cmp op, Vector128<byte> w)
        {
            Vector128<int> v0 = Vector128.Load(p);
            Vector128<int> v1 = Vector128.Load(p + 4);
            Vector128<int> v2 = Vector128.Load(p + 8);
            Vector128<int> v3 = Vector128.Load(p + 12);
            Vector128<int> c0, c1, c2, c3;
            switch (op)
            {
                case Cmp.Gt:
                case Cmp.Le:
                    c0 = AdvSimd.CompareGreaterThan(v0, vr);
                    c1 = AdvSimd.CompareGreaterThan(v1, vr);
                    c2 = AdvSimd.CompareGreaterThan(v2, vr);
                    c3 = AdvSimd.CompareGreaterThan(v3, vr);
                    break;
                case Cmp.Lt:
                case Cmp.Ge:
                    c0 = AdvSimd.CompareGreaterThan(vr, v0);
                    c1 = AdvSimd.CompareGreaterThan(vr, v1);
                    c2 = AdvSimd.CompareGreaterThan(vr, v2);
                    c3 = AdvSimd.CompareGreaterThan(vr, v3);
                    break;
                default:
                    c0 = AdvSimd.CompareEqual(v0, vr);
                    c1 = AdvSimd.CompareEqual(v1, vr);
                    c2 = AdvSimd.CompareEqual(v2, vr);
                    c3 = AdvSimd.CompareEqual(v3, vr);
                    break;
            }
            Vector128<ushort> s0 = AdvSimd.ExtractNarrowingUpper(AdvSimd.ExtractNarrowingLower(c0.AsUInt32()), c1.AsUInt32());
            Vector128<ushort> s1 = AdvSimd.ExtractNarrowingUpper(AdvSimd.ExtractNarrowingLower(c2.AsUInt32()), c3.AsUInt32());
            Vector128<byte> b = AdvSimd.ExtractNarrowingUpper(AdvSimd.ExtractNarrowingLower(s0), s1) & w;
            b = AdvSimd.Arm64.AddPairwise(b, b);
            b = AdvSimd.Arm64.AddPairwise(b, b);
            return AdvSimd.Arm64.AddPairwise(b, b).AsUInt16().ToScalar();
        }
#endif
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
            if (masks < 0 || masks > ushort.MaxValue || chunkCount < 0) throw new ArgumentOutOfRangeException(nameof(masks), "mask ids are ushort and 0xFFFF means no mask, so at most 65535 masks");
            Header* p = (Header*)Mem.Alloc(sizeof(Header));
            p->Masks = masks;
            p->ChunkCount = chunkCount;
            p->Words = (ulong*)Mem.Alloc((long)masks * chunkCount * 8);
            p->Refs = (int*)Mem.Alloc((long)masks * 4);
            return new MaskStore(p);
        }

        public bool IsCreated { get { return h != null; } }

        public void Dispose()
        {
            if (h == null) return;
            Mem.Free(h->Words);
            Mem.Free(h->Refs);
            Mem.Free(h);
        }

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
