using System;
using System.Runtime.InteropServices;
using Sv.Unity;
using Unity.Entities;

namespace Bond.Unity.Sv
{
    /// <summary>A handle to the driver, published on a singleton entity next to sv's <c>SvWorldHandle</c>.</summary>
    public struct BondSvHandle : IComponentData
    {
        public IntPtr Value;
    }

    public static class BondSvEntities
    {
        /// <summary>Publishes the driver so the Bond systems run it around <c>SvStepSystem</c>. Returns the handle entity.</summary>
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

        public static IBondSvDriver DriverOf(in BondSvHandle handle) =>
            handle.Value == IntPtr.Zero ? null : GCHandle.FromIntPtr(handle.Value).Target as IBondSvDriver;
    }

    /// <summary>
    /// Runs before sv steps: Bond applies the frame's ops (commands, reactor effects, expiries) into the sv world.
    /// When the driver says not to step (paused, or between steps at its rate), sv's step system is switched off
    /// for this update, so sv and Bond never drift apart.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(SvStepSystem))]
    public partial class BondSvApplySystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<BondSvHandle>();
        }

        protected override void OnUpdate()
        {
            IBondSvDriver driver = BondSvEntities.DriverOf(SystemAPI.GetSingleton<BondSvHandle>());
            bool step = driver != null && driver.BeforeStep(SystemAPI.Time.DeltaTime);
            SetSvStep(step);
        }

        /// <summary>When the driver goes away, sv's step system runs on its own again.</summary>
        protected override void OnStopRunning()
        {
            SetSvStep(true);
        }

        void SetSvStep(bool enabled)
        {
            SystemHandle sv = World.GetExistingSystem<SvStepSystem>();
            if (sv != SystemHandle.Null) World.Unmanaged.ResolveSystemStateRef(sv).Enabled = enabled;
        }
    }

    /// <summary>Runs after sv steps: sv's events of that frame become edges, and Bond's reactors observe them.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(SvStepSystem))]
    public partial class BondSvObserveSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<BondSvHandle>();
        }

        protected override void OnUpdate()
        {
            BondSvEntities.DriverOf(SystemAPI.GetSingleton<BondSvHandle>())?.AfterStep();
        }
    }
}
