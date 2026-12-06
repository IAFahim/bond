using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if UNITY_5_3_OR_NEWER
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
#endif

namespace Bond
{
    /// <summary>
    /// Unmanaged memory. Every allocation, clear and copy in Bond.Core goes through this class,
    /// so a Unity build can map it to UnsafeUtility in one place.
    /// Alloc and Free are cold path only (create, dispose).
    ///
    /// The netstandard2.1 build (Unity) uses the portable branches below. Define BOND_PORTABLE to force
    /// them on any target; eng/bond-verify.sh runs the whole suite that way too.
    /// </summary>
    public static unsafe class Mem
    {
        public const int Align = 64;

        /// <summary>Zeroed and 64-byte aligned.</summary>
        public static void* Alloc(long bytes)
        {
            if (bytes < 1) bytes = 1;
            void* p;
#if UNITY_5_3_OR_NEWER
            p = UnsafeUtility.Malloc(bytes, Align, Allocator.Persistent);
#elif NET6_0_OR_GREATER && !BOND_PORTABLE
            p = NativeMemory.AlignedAlloc((nuint)bytes, Align);
#else
            // Over-allocate and keep the raw pointer just in front of the aligned block.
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
#if UNITY_5_3_OR_NEWER
            if (bytes > 0) UnsafeUtility.MemClear(p, bytes);
#else
            byte* b = (byte*)p;
            while (bytes > 0)
            {
                int n = bytes > (1 << 30) ? (1 << 30) : (int)bytes;
                new Span<byte>(b, n).Clear();
                b += n;
                bytes -= n;
            }
#endif
        }

        public static void Copy(void* destination, void* source, long bytes)
        {
#if UNITY_5_3_OR_NEWER
            if (bytes > 0) UnsafeUtility.MemCpy(destination, source, bytes);
#else
            Buffer.MemoryCopy(source, destination, bytes, bytes);
#endif
        }

        public static void Fill(int* p, int count, int value)
        {
            for (int i = 0; i < count; i++) p[i] = value;
        }
    }

    /// <summary>Bit tricks that also exist on netstandard2.1.</summary>
    public static class Bits
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int PopCount(ulong v)
        {
#if NETCOREAPP3_0_OR_GREATER && !BOND_PORTABLE
            return System.Numerics.BitOperations.PopCount(v);
#else
            v -= (v >> 1) & 0x5555555555555555UL;
            v = (v & 0x3333333333333333UL) + ((v >> 2) & 0x3333333333333333UL);
            v = (v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
            return (int)((v * 0x0101010101010101UL) >> 56);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int PopCount32(uint v)
        {
#if NETCOREAPP3_0_OR_GREATER && !BOND_PORTABLE
            return System.Numerics.BitOperations.PopCount(v);
#else
            v -= (v >> 1) & 0x55555555U;
            v = (v & 0x33333333U) + ((v >> 2) & 0x33333333U);
            v = (v + (v >> 4)) & 0x0F0F0F0FU;
            return (int)((v * 0x01010101U) >> 24);
#endif
        }

        /// <summary>Index of the lowest set bit. 64 when v is 0.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Tzcnt(ulong v)
        {
#if NETCOREAPP3_0_OR_GREATER && !BOND_PORTABLE
            return System.Numerics.BitOperations.TrailingZeroCount(v);
#else
            if (v == 0) return 64;
            return PopCount((v & (~v + 1)) - 1);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Tzcnt32(uint v)
        {
#if NETCOREAPP3_0_OR_GREATER && !BOND_PORTABLE
            return System.Numerics.BitOperations.TrailingZeroCount(v);
#else
            if (v == 0) return 32;
            return PopCount32((v & (~v + 1)) - 1);
#endif
        }

        /// <summary>Smallest power of two that is at least v (and at least 1).</summary>
        public static int CeilPow2(int v)
        {
            if (v <= 1) return 1;
            uint x = (uint)(v - 1);
            x |= x >> 1; x |= x >> 2; x |= x >> 4; x |= x >> 8; x |= x >> 16;
            return (int)(x + 1);
        }

        public static bool IsPow2(int v) { return v > 0 && (v & (v - 1)) == 0; }
    }

    /// <summary>Hashes. Not for security: for tables, names and digests.</summary>
    public static unsafe class Hash64
    {
        public const ulong Offset = 14695981039346656037UL;
        public const ulong Prime = 1099511628211UL;

        /// <summary>splitmix64 finalizer: a bijection on 64 bits with good avalanche.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong Mix(ulong x)
        {
            x ^= x >> 30; x *= 0xBF58476D1CE4E5B9UL;
            x ^= x >> 27; x *= 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return x;
        }

        /// <summary>FNV-1a over bytes, continued from h.</summary>
        public static ulong Bytes(byte* p, int count, ulong h)
        {
            for (int i = 0; i < count; i++) { h ^= p[i]; h *= Prime; }
            return h;
        }

        /// <summary>
        /// The hash of a spoken or registered name. ASCII letters are lower-cased, leading, trailing
        /// and repeated white space is dropped. "  Orc   Chieftain " and "orc chieftain" hash the same.
        /// Never returns 0.
        /// </summary>
        public static ulong Name(ReadOnlySpan<byte> utf8)
        {
            ulong h = Offset;
            bool pendingSpace = false, any = false;
            for (int i = 0; i < utf8.Length; i++)
            {
                byte c = utf8[i];
                if (c <= 0x20) { pendingSpace = any; continue; }
                if (pendingSpace) { h ^= 0x20; h *= Prime; pendingSpace = false; }
                if (c >= (byte)'A' && c <= (byte)'Z') c = (byte)(c + 32);
                h ^= c; h *= Prime;
                any = true;
            }
            h = Mix(h);
            return h == 0 ? 1 : h;
        }
    }

    /// <summary>
    /// The one place where numbers from a model (floats) become the integers the simulation uses.
    /// Call these once, when a command is admitted. Only the integers are journaled.
    /// </summary>
    public static class Fixed
    {
        /// <summary>Round half away from zero. False for NaN, infinity, or a result outside int.</summary>
        public static bool TryRound(double v, out int result)
        {
            double r = Math.Round(v, MidpointRounding.AwayFromZero);
            if (!(r >= int.MinValue && r <= int.MaxValue)) { result = 0; return false; }
            result = (int)r;
            return true;
        }

        public static bool TryScale(double v, double scale, out int result)
        {
            return TryRound(v * scale, out result);
        }

        /// <summary>20 (percent) becomes 2000 (basis points).</summary>
        public static bool PercentToBasisPoints(double percent, out int basisPoints)
        {
            return TryScale(percent, 100.0, out basisPoints);
        }

        /// <summary>A confidence in 0..1 becomes 0..10000. NaN becomes 0.</summary>
        public static int ConfidenceToBasisPoints(float confidence)
        {
            if (!(confidence > 0f)) return 0;
            if (confidence >= 1f) return 10000;
            return (int)((double)confidence * 10000.0 + 0.5);
        }

        /// <summary>Seconds become whole frames, rounded up. False for NaN, negative or too large.</summary>
        public static bool SecondsToFrames(double seconds, int framesPerSecond, out int frames)
        {
            frames = 0;
            if (!(seconds >= 0) || framesPerSecond <= 0) return false;
            if (!(Math.Ceiling(seconds * framesPerSecond) <= int.MaxValue)) return false;
            long micro = (long)Math.Round(seconds * 1000000.0);
            long f = (micro * framesPerSecond + 999999) / 1000000;
            if (f > int.MaxValue) return false;
            frames = (int)f;
            return true;
        }
    }
}
