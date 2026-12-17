using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if UNITY_5_3_OR_NEWER
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
#endif

namespace Bond.Bind
{
    public unsafe struct IntSource
    {
        public int* Base;
        public int ChunkStride;
        public int** Chunks;

        public static IntSource Dense(int* values)
        {
            return new IntSource { Base = values, ChunkStride = 64 };
        }

        public static IntSource Strided(int* firstChunk, int chunkStride)
        {
            return new IntSource { Base = firstChunk, ChunkStride = chunkStride };
        }

        public static IntSource ChunkTable(int** chunks)
        {
            return new IntSource { Chunks = chunks };
        }

        public bool IsEmpty => Base == null && Chunks == null;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int* Chunk(int chunk)
        {
            return Chunks != null ? Chunks[chunk] : Base + (long)chunk * ChunkStride;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int At(int index)
        {
            return Chunk(index >> 6)[index & 63];
        }
    }

    public unsafe struct FloatSource
    {
        public byte* Base;
        public int Stride;

        public static FloatSource Dense(float* values)
        {
            return new FloatSource { Base = (byte*)values, Stride = sizeof(float) };
        }

        public static FloatSource Field(void* first, int stride)
        {
            return new FloatSource { Base = (byte*)first, Stride = stride };
        }

        public bool IsEmpty => Base == null;

        public bool IsDense => Stride == sizeof(float);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float At(long index)
        {
            return *(float*)(Base + index * Stride);
        }
    }

    public static unsafe class Bits
    {
        public static int Words(int count)
        {
            return (count + 63) >> 6;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Set(ulong* words, int index)
        {
            words[index >> 6] |= 1UL << (index & 63);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Clear(ulong* words, int index)
        {
            words[index >> 6] &= ~(1UL << (index & 63));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Get(ulong* words, int index)
        {
            return (words[index >> 6] & (1UL << (index & 63))) != 0;
        }

        public static void SetRange(ulong* words, int start, int count)
        {
            int end = start + count;
            for (int i = start; i < end;)
            {
                if ((i & 63) == 0 && end - i >= 64)
                {
                    words[i >> 6] = ulong.MaxValue;
                    i += 64;
                }
                else
                {
                    words[i >> 6] |= 1UL << (i & 63);
                    i++;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Lowest(ulong word)
        {
#if NETCOREAPP3_0_OR_GREATER && !BOND_PORTABLE
            return System.Numerics.BitOperations.TrailingZeroCount(word);
#else
            int n = 0;
            if ((word & 0xFFFFFFFFUL) == 0) { n += 32; word >>= 32; }
            if ((word & 0xFFFFUL) == 0) { n += 16; word >>= 16; }
            if ((word & 0xFFUL) == 0) { n += 8; word >>= 8; }
            if ((word & 0xFUL) == 0) { n += 4; word >>= 4; }
            if ((word & 0x3UL) == 0) { n += 2; word >>= 2; }
            if ((word & 0x1UL) == 0) n += 1;
            return n;
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Count(ulong word)
        {
#if NETCOREAPP3_0_OR_GREATER && !BOND_PORTABLE
            return System.Numerics.BitOperations.PopCount(word);
#else
            word -= (word >> 1) & 0x5555555555555555UL;
            word = (word & 0x3333333333333333UL) + ((word >> 2) & 0x3333333333333333UL);
            word = (word + (word >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
            return (int)((word * 0x0101010101010101UL) >> 56);
#endif
        }
    }

    public static unsafe class BindMemory
    {
        const int Align = 64;

        public static void* Alloc(long bytes)
        {
            if (bytes < 1) bytes = 1;
            void* p;
#if UNITY_5_3_OR_NEWER
            p = UnsafeUtility.Malloc(bytes, Align, Allocator.Persistent);
#elif NET6_0_OR_GREATER && !BOND_PORTABLE
            p = NativeMemory.AlignedAlloc((nuint)bytes, Align);
#else
            IntPtr raw = Marshal.AllocHGlobal(new IntPtr(bytes + Align + sizeof(void*)));
            long aligned = ((long)raw + sizeof(void*) + (Align - 1)) & ~(long)(Align - 1);
            ((void**)aligned)[-1] = (void*)raw;
            p = (void*)aligned;
#endif
            if (p == null) throw new OutOfMemoryException();
            Clear(p, bytes);
            return p;
        }

        public static void Free(void* p)
        {
            if (p == null) return;
#if UNITY_5_3_OR_NEWER
            UnsafeUtility.Free(p, Allocator.Persistent);
#elif NET6_0_OR_GREATER && !BOND_PORTABLE
            NativeMemory.AlignedFree(p);
#else
            Marshal.FreeHGlobal((IntPtr)((void**)p)[-1]);
#endif
        }

        public static void Clear(void* p, long bytes)
        {
            byte* b = (byte*)p;
            while (bytes > 0)
            {
                int n = bytes > (1 << 30) ? (1 << 30) : (int)bytes;
                new Span<byte>(b, n).Clear();
                b += n;
                bytes -= n;
            }
        }
    }
}
