using System;
using System.Runtime.InteropServices;

namespace Bond
{
    public static unsafe partial class Mem
    {
        static void* AllocateAligned(long bytes)
        {
#if NET6_0_OR_GREATER && !BOND_PORTABLE
            return NativeMemory.AlignedAlloc((nuint)bytes, Align);
#else
            IntPtr raw = Marshal.AllocHGlobal(new IntPtr(bytes + Align + sizeof(void*)));
            long aligned = ((long)raw + sizeof(void*) + (Align - 1)) & ~(long)(Align - 1);
            ((void**)aligned)[-1] = (void*)raw;
            return (void*)aligned;
#endif
        }

        static void FreeAligned(void* p)
        {
#if NET6_0_OR_GREATER && !BOND_PORTABLE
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

        public static void Copy(void* destination, void* source, long bytes)
        {
            Buffer.MemoryCopy(source, destination, bytes, bytes);
        }
    }
}
