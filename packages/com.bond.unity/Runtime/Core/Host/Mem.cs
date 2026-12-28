using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Bond
{
    public static unsafe partial class Mem
    {
        static void* AllocateAligned(long bytes)
        {
            return UnsafeUtility.Malloc(bytes, Align, Allocator.Persistent);
        }

        static void FreeAligned(void* p)
        {
            UnsafeUtility.Free(p, Allocator.Persistent);
        }

        public static void Clear(void* p, long bytes)
        {
            if (bytes > 0) UnsafeUtility.MemClear(p, bytes);
        }

        public static void Copy(void* destination, void* source, long bytes)
        {
            if (bytes > 0) UnsafeUtility.MemCpy(destination, source, bytes);
        }
    }
}
