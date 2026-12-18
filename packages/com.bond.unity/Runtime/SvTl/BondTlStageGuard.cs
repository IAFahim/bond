using System;
using System.Runtime.InteropServices;
using Unity.Entities;

namespace Bond.Unity.Sv.Tl
{
    [DisableAutoCreation]
    partial struct BondTlStageGuard : ISystem
    {
        IntPtr stage;

        public static SystemHandle Watch(World world, BondTlStage stage)
        {
            SystemHandle guard = world.CreateSystem<BondTlStageGuard>();
            world.Unmanaged.GetUnsafeSystemRef<BondTlStageGuard>(guard).stage = GCHandle.ToIntPtr(GCHandle.Alloc(stage));
            return guard;
        }

        public static void Leave(World world, SystemHandle guard)
        {
            world.Unmanaged.GetUnsafeSystemRef<BondTlStageGuard>(guard).Take();
            world.DestroySystem(guard);
        }

        public void OnDestroy(ref SystemState state) => Take()?.WorldCloses();

        BondTlStage Take()
        {
            if (stage == IntPtr.Zero) return null;
            GCHandle handle = GCHandle.FromIntPtr(stage);
            stage = IntPtr.Zero;
            var watched = (BondTlStage)handle.Target;
            handle.Free();
            return watched;
        }
    }
}
