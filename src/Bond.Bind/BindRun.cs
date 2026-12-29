using System.Runtime.CompilerServices;
#if NET7_0_OR_GREATER && !BOND_PORTABLE
using System.Runtime.Intrinsics;
#endif

namespace Bond.Bind
{
    public static unsafe class BindRun
    {
        public static void Run(BindRows* rows)
        {
            long touched = 0;
            bool vector = !rows->Scalar && Vectors;
            int chunks = rows->Chunks;
            for (int i = 0; i < rows->LaneCount; i++)
                touched += RunLane(rows->Lanes + i, chunks, vector);
            for (int i = 0; i < rows->FlagCount; i++)
                touched += RunFlag(rows->Flags + i, chunks, vector);
            for (int i = 0; i < rows->AddCount; i++)
                touched += RunAdd(rows->Adds + i, chunks, vector);
            rows->Touched = touched;
        }

        static bool Vectors
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
#if NET7_0_OR_GREATER && !BOND_PORTABLE
                return Vector256.IsHardwareAccelerated;
#else
                return false;
#endif
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Convert(LaneToFloatRow* row, int value)
        {
            float x = (float)value * row->Scale;
            float f;
            if (row->Conversion == Conversion.Reciprocal) f = x > 0f ? 1f / x : 0f;
            else f = x + row->Offset;
            if (f < row->Min) f = row->Min;
            if (f > row->Max) f = row->Max;
            return f;
        }

        static long RunLane(LaneToFloatRow* row, int chunks, bool vector)
        {
            long touched = 0;
            ulong* members = row->Members;
            ulong* seenWords = row->Seen;
            for (int c = 0; c < chunks; c++)
            {
                ulong m = members[c];
                if (m == 0)
                {
                    if (seenWords != null) seenWords[c] = 0;
                    continue;
                }
                touched += Bits.Count(m);
                ulong seen = seenWords != null ? seenWords[c] : 0UL;
                ulong dirty;
                int stride = row->TargetStride == 0 ? sizeof(float) : row->TargetStride;
                byte* dst = (byte*)row->Target + ((long)c << 6) * stride;
                int* shadow = row->Shadow != null ? row->Shadow + ((long)c << 6) : null;
                if (row->Map != null)
                {
                    dirty = LaneMapped(row, c, ref m, dst, stride, shadow, seen);
                }
                else
                {
                    int* src = row->Source.Chunk(c);
#if NET7_0_OR_GREATER && !BOND_PORTABLE
                    if (vector && m == ulong.MaxValue && stride == sizeof(float))
                        dirty = LaneChunkVector(row, src, (float*)dst, shadow, seen);
                    else
#endif
                        dirty = LaneChunkScalar(row, src, dst, stride, shadow, m, seen);
                }
                // Remember only the members this row actually owned on this run.
                if (seenWords != null) seenWords[c] = m;
                if (row->Dirty != null && dirty != 0) row->Dirty[c] |= dirty;
            }
            return touched;
        }

        static ulong LaneChunkScalar(LaneToFloatRow* row, int* src, byte* dst, int stride, int* shadow, ulong m, ulong seen)
        {
            ulong dirty = 0;
            while (m != 0)
            {
                int r = Bits.Lowest(m);
                m &= m - 1;
                int v = src[r];
                if (((seen >> r) & 1UL) != 0 && shadow[r] == v) continue;
                if (shadow != null) shadow[r] = v;
                *(float*)(dst + (long)r * stride) = Convert(row, v);
                dirty |= 1UL << r;
            }
            return dirty;
        }

        static ulong LaneMapped(LaneToFloatRow* row, int c, ref ulong members, byte* dst, int stride, int* shadow, ulong seen)
        {
            ulong dirty = 0;
            int first = c << 6;
            ulong m = members;
            while (m != 0)
            {
                int r = Bits.Lowest(m);
                m &= m - 1;
                int s = row->Map[first + r];
                if (s < 0)
                {
                    members &= ~(1UL << r);
                    continue;
                }
                int v = row->Source.At(s);
                if (((seen >> r) & 1UL) != 0 && shadow[r] == v) continue;
                if (shadow != null) shadow[r] = v;
                *(float*)(dst + (long)r * stride) = Convert(row, v);
                dirty |= 1UL << r;
            }
            return dirty;
        }

#if NET7_0_OR_GREATER && !BOND_PORTABLE
        static ulong LaneChunkVector(LaneToFloatRow* row, int* src, float* dst, int* shadow, ulong seen)
        {
            Vector256<float> scale = Vector256.Create(row->Scale);
            Vector256<float> offset = Vector256.Create(row->Offset);
            Vector256<float> min = Vector256.Create(row->Min);
            Vector256<float> max = Vector256.Create(row->Max);
            Vector256<float> zero = Vector256<float>.Zero;
            Vector256<float> one = Vector256.Create(1f);
            Vector256<int> lanes = Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128);
            bool reciprocal = row->Conversion == Conversion.Reciprocal;
            ulong dirty = 0;
            for (int k = 0; k < 64; k += 8)
            {
                Vector256<int> v = Vector256.Load(src + k);
                uint changed = 0xFFu;
                Vector256<int> same = Vector256<int>.Zero;
                int seenByte = (int)((seen >> k) & 0xFFu);
                if (shadow != null && seenByte != 0)
                {
                    Vector256<int> seenLanes = Vector256.Equals(lanes & Vector256.Create(seenByte), lanes);
                    same = Vector256.Equals(v, Vector256.Load(shadow + k)) & seenLanes;
                    changed = ~same.ExtractMostSignificantBits() & 0xFFu;
                    if (changed == 0) continue;
                }
                if (shadow != null) v.Store(shadow + k);
                Vector256<float> x = Vector256.ConvertToSingle(v) * scale;
                Vector256<float> f = reciprocal
                    ? Vector256.ConditionalSelect(Vector256.GreaterThan(x, zero), one / x, zero)
                    : x + offset;
                f = Vector256.ConditionalSelect(Vector256.LessThan(f, min), min, f);
                f = Vector256.ConditionalSelect(Vector256.GreaterThan(f, max), max, f);
                if (changed != 0xFFu) f = Vector256.ConditionalSelect(same.AsSingle(), Vector256.Load(dst + k), f);
                f.Store(dst + k);
                dirty |= (ulong)changed << k;
            }
            return dirty;
        }
#endif

        static long RunFlag(FlagSelectRow* row, int chunks, bool vector)
        {
            long touched = 0;
            ulong* members = row->Members;
            for (int c = 0; c < chunks; c++)
            {
                ulong m = members[c];
                if (m == 0) continue;
                touched += Bits.Count(m);
                ulong valid = m;
                ulong on = row->Map != null ? FlagMapped(row, c, ref valid) : FlagOn(row, c, m, vector);
                ulong changed;
                if (row->Into == FlagInto.Bits)
                {
                    ulong old = row->TargetBits[c];
                    ulong next = (old & ~valid) | (on & valid);
                    row->TargetBits[c] = next;
                    changed = old ^ next;
                }
                else
                {
                    int stride = row->WordStride == 0 ? sizeof(uint) : row->WordStride;
                    byte* words = (byte*)row->Words + ((long)c << 6) * stride;
#if NET7_0_OR_GREATER && !BOND_PORTABLE
                    if (vector && stride == sizeof(uint))
                        changed = WordsVector(row, (uint*)words, on, valid);
                    else
#endif
                        changed = WordsScalar(row, words, stride, on, valid);
                }
                if (row->Changed != null && changed != 0) row->Changed[c] |= changed;
            }
            return touched;
        }

        static ulong FlagMapped(FlagSelectRow* row, int c, ref ulong valid)
        {
            ulong on = 0;
            ulong m = valid;
            int first = c << 6;
            while (m != 0)
            {
                int r = Bits.Lowest(m);
                m &= m - 1;
                int s = row->Map[first + r];
                if (s < 0)
                {
                    valid &= ~(1UL << r);
                    continue;
                }
                bool set;
                if (row->From == FlagFrom.IntLane) set = row->Lane.At(s) >= row->Threshold;
                else if (row->From == FlagFrom.Bytes) set = row->Bytes[(long)s * row->ByteStride] != 0;
                else set = (row->SourceBits[s >> 6] & (1UL << (s & 63))) != 0;
                if (set) on |= 1UL << r;
            }
            return on;
        }

        static ulong FlagOn(FlagSelectRow* row, int c, ulong m, bool vector)
        {
            if (row->From == FlagFrom.Bits) return row->SourceBits[c];
            ulong on = 0;
            if (row->From == FlagFrom.IntLane)
            {
                int* src = row->Lane.Chunk(c);
                int threshold = row->Threshold;
#if NET7_0_OR_GREATER && !BOND_PORTABLE
                if (vector)
                {
                    Vector256<int> t = Vector256.Create(threshold);
                    for (int k = 0; k < 64; k += 8)
                        on |= (ulong)Vector256.GreaterThanOrEqual(Vector256.Load(src + k), t).ExtractMostSignificantBits() << k;
                    return on;
                }
#endif
                if (m == ulong.MaxValue)
                {
                    for (int r = 0; r < 64; r++) on |= (src[r] >= threshold ? 1UL : 0UL) << r;
                    return on;
                }
                while (m != 0)
                {
                    int r = Bits.Lowest(m);
                    m &= m - 1;
                    if (src[r] >= threshold) on |= 1UL << r;
                }
                return on;
            }
            byte* bytes = row->Bytes + (((long)c << 6) * row->ByteStride);
            int stride = row->ByteStride;
#if NET7_0_OR_GREATER && !BOND_PORTABLE
            if (vector && stride == 1)
            {
                Vector256<byte> zero = Vector256<byte>.Zero;
                ulong low = ~Vector256.Equals(Vector256.Load(bytes), zero).ExtractMostSignificantBits() & 0xFFFFFFFFUL;
                ulong high = ~Vector256.Equals(Vector256.Load(bytes + 32), zero).ExtractMostSignificantBits() & 0xFFFFFFFFUL;
                return low | (high << 32);
            }
#endif
            if (m == ulong.MaxValue)
            {
                for (int r = 0; r < 64; r++) on |= (bytes[(long)r * stride] != 0 ? 1UL : 0UL) << r;
                return on;
            }
            while (m != 0)
            {
                int r = Bits.Lowest(m);
                m &= m - 1;
                if (bytes[(long)r * stride] != 0) on |= 1UL << r;
            }
            return on;
        }

        static ulong WordsScalar(FlagSelectRow* row, byte* words, int stride, ulong on, ulong m)
        {
            uint mask = row->Mask;
            uint onBits = row->On & mask;
            uint offBits = row->Off & mask;
            ulong changed = 0;
            while (m != 0)
            {
                int r = Bits.Lowest(m);
                m &= m - 1;
                uint* word = (uint*)(words + (long)r * stride);
                uint old = *word;
                uint next = (old & ~mask) | (((on >> r) & 1UL) != 0 ? onBits : offBits);
                if (next == old) continue;
                *word = next;
                changed |= 1UL << r;
            }
            return changed;
        }

#if NET7_0_OR_GREATER && !BOND_PORTABLE
        static ulong WordsVector(FlagSelectRow* row, uint* words, ulong on, ulong valid)
        {
            Vector256<uint> mask = Vector256.Create(row->Mask);
            Vector256<uint> keep = ~mask;
            Vector256<uint> onBits = Vector256.Create(row->On & row->Mask);
            Vector256<uint> offBits = Vector256.Create(row->Off & row->Mask);
            Vector256<uint> lanes = Vector256.Create(1u, 2u, 4u, 8u, 16u, 32u, 64u, 128u);
            ulong changed = 0;
            for (int k = 0; k < 64; k += 8)
            {
                uint validByte = (uint)(valid >> k) & 0xFFu;
                if (validByte == 0) continue;
                Vector256<uint> pick = Vector256.Equals(lanes & Vector256.Create((uint)(on >> k) & 0xFFu), lanes);
                Vector256<uint> old = Vector256.Load(words + k);
                Vector256<uint> next = (old & keep) | Vector256.ConditionalSelect(pick, onBits, offBits);
                if (validByte != 0xFFu) next = Vector256.ConditionalSelect(Vector256.Equals(lanes & Vector256.Create(validByte), lanes), next, old);
                uint diff = ~Vector256.Equals(next, old).ExtractMostSignificantBits() & 0xFFu;
                if (diff == 0) continue;
                next.Store(words + k);
                changed |= (ulong)diff << k;
            }
            return changed;
        }
#endif

        static long RunAdd(AddScaledRow* row, int chunks, bool vector)
        {
            long touched = 0;
            ulong* members = row->Members;
            float k = row->K;
            for (int c = 0; c < chunks; c++)
            {
                ulong m = members[c];
                if (m == 0) continue;
                touched += Bits.Count(m);
                int stride = row->TargetStride == 0 ? sizeof(float) : row->TargetStride;
                AddComponent(row->X, row->TargetX, stride, k, c, m, row->Map, vector);
                AddComponent(row->Y, row->TargetY, stride, k, c, m, row->Map, vector);
                AddComponent(row->Z, row->TargetZ, stride, k, c, m, row->Map, vector);
            }
            return touched;
        }

        static void AddComponent(FloatSource src, float* target, int targetStride, float k, int c, ulong m, int* map, bool vector)
        {
            if (src.Base == null || target == null) return;
            byte* dstBytes = (byte*)target + ((long)c << 6) * targetStride;
            int first = c << 6;
#if NET7_0_OR_GREATER && !BOND_PORTABLE
            if (vector && map == null && m == ulong.MaxValue && src.Stride == sizeof(float) && targetStride == sizeof(float))
            {
                float* dst = (float*)dstBytes;
                float* s = (float*)src.Base + first;
                Vector256<float> kv = Vector256.Create(k);
                for (int i = 0; i < 64; i += 8)
                    (Vector256.Load(dst + i) + Vector256.Load(s + i) * kv).Store(dst + i);
                return;
            }
#endif
            if (map == null && m == ulong.MaxValue)
            {
                byte* b = src.Base + (long)first * src.Stride;
                int stride = src.Stride;
                for (int r = 0; r < 64; r++)
                {
                    float product = *(float*)(b + (long)r * stride) * k;
                    float* d = (float*)(dstBytes + (long)r * targetStride);
                    *d = *d + product;
                }
                return;
            }
            while (m != 0)
            {
                int r = Bits.Lowest(m);
                m &= m - 1;
                int s = map != null ? map[first + r] : first + r;
                if (s < 0) continue;
                float product = src.At(s) * k;
                float* d = (float*)(dstBytes + (long)r * targetStride);
                *d = *d + product;
            }
        }
    }
}
