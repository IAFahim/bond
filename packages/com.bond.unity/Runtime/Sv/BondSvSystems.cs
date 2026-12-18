using System;
using System.Runtime.InteropServices;
using Sv.Unity;
using Unity.Collections;
using Unity.Entities;

namespace Bond.Unity.Sv
{
    public struct BondSvHandle : IComponentData
    {
        public IntPtr Value;
    }

    public static class BondSvEntities
    {
        public static Entity Publish(EntityManager manager, IBondSvDriver driver)
        {
            var entity = manager.CreateEntity(typeof(BondSvHandle));
            manager.SetComponentData(entity, new BondSvHandle { Value = GCHandle.ToIntPtr(GCHandle.Alloc(driver)) });
            return entity;
        }

        public static void Unpublish(EntityManager manager, Entity handleEntity)
        {
            if (!manager.Exists(handleEntity)) return;
            var handle = manager.GetComponentData<BondSvHandle>(handleEntity);
            if (handle.Value != IntPtr.Zero) GCHandle.FromIntPtr(handle.Value).Free();
            manager.DestroyEntity(handleEntity);
        }

        public static bool HasRenderFrameWorld(EntityManager manager)
        {
            using var query = new EntityQueryBuilder(Allocator.Temp).WithAll<SvWorldHandle>().WithAbsent<SvFixedStep>().Build(manager);
            return !query.IsEmptyIgnoreFilter;
        }

        public static IBondSvDriver DriverOf(in BondSvHandle handle) =>
            handle.Value == IntPtr.Zero ? null : GCHandle.FromIntPtr(handle.Value).Target as IBondSvDriver;
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(SvStepSystem))]
    public partial struct BondSvApplySystem : ISystem, ISystemStartStop
    {
        EntityQuery drivers;

        public void OnCreate(ref SystemState state)
        {
            drivers = new EntityQueryBuilder(Allocator.Temp).WithAll<BondSvHandle>().Build(ref state);
            state.RequireForUpdate(drivers);
        }

        public void OnStartRunning(ref SystemState state)
        {
        }

        public void OnUpdate(ref SystemState state)
        {
            bool svStepsThisUpdate = false;
            using (NativeArray<BondSvHandle> handles = drivers.ToComponentDataArray<BondSvHandle>(Allocator.Temp))
                for (int i = 0; i < handles.Length; i++)
                {
                    IBondSvDriver driver = BondSvEntities.DriverOf(handles[i]);
                    if (driver != null && driver.BeforeStep(SystemAPI.Time.DeltaTime)) svStepsThisUpdate = true;
                }
            SetSvStepEnabled(ref state, svStepsThisUpdate);
        }

        public void OnStopRunning(ref SystemState state)
        {
            SetSvStepEnabled(ref state, true);
        }

        public void OnDestroy(ref SystemState state)
        {
            using NativeArray<Entity> handleEntities = drivers.ToEntityArray(Allocator.Temp);
            foreach (Entity handleEntity in handleEntities)
            {
                var handle = state.EntityManager.GetComponentData<BondSvHandle>(handleEntity);
                if (handle.Value == IntPtr.Zero) continue;
                GCHandle.FromIntPtr(handle.Value).Free();
                state.EntityManager.SetComponentData(handleEntity, default(BondSvHandle));
            }
        }

        static void SetSvStepEnabled(ref SystemState state, bool enabled)
        {
            SystemHandle svStep = state.WorldUnmanaged.GetExistingUnmanagedSystem<SvStepSystem>();
            if (svStep != SystemHandle.Null) state.WorldUnmanaged.ResolveSystemStateRef(svStep).Enabled = enabled;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(SvStepSystem))]
    public partial struct BondSvObserveSystem : ISystem
    {
        EntityQuery drivers;

        public void OnCreate(ref SystemState state)
        {
            drivers = new EntityQueryBuilder(Allocator.Temp).WithAll<BondSvHandle>().Build(ref state);
            state.RequireForUpdate(drivers);
        }

        public void OnUpdate(ref SystemState state)
        {
            using (NativeArray<BondSvHandle> handles = drivers.ToComponentDataArray<BondSvHandle>(Allocator.Temp))
                for (int i = 0; i < handles.Length; i++)
                    BondSvEntities.DriverOf(handles[i])?.AfterStep();
        }
    }
}
