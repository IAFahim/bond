using global::Py;
using global::Py.Unity;
using Unity.Entities;

namespace Bond.Unity.Sv.PyScene
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PyTriggerEventSystem))]
    public partial struct BondPySceneSystem : ISystem
    {
        EntityQuery drivers;
        EntityQuery worlds;

        public void OnCreate(ref SystemState state)
        {
            drivers = state.GetEntityQuery(ComponentType.ReadOnly<BondSvHandle>());
            worlds = state.GetEntityQuery(ComponentType.ReadOnly<PyWorld>());
            state.RequireForUpdate(drivers);
            state.RequireForUpdate(worlds);
            state.RequireForUpdate<BondPySurface>();
            state.RequireForUpdate<BondUnit>();
        }

        public unsafe void OnUpdate(ref SystemState state)
        {
            if (drivers.CalculateEntityCount() != 1 || worlds.CalculateEntityCount() != 1 ||
                worlds.GetSingleton<PyWorld>().Value == null) return;
            var handle = drivers.GetSingleton<BondSvHandle>();
            if (BondSvEntities.DriverOf(handle) is not IBondSceneReactions driver || !driver.Listening) return;

            var units = SystemAPI.GetComponentLookup<BondUnit>(true);
            var bodies = SystemAPI.GetComponentLookup<PyBody>(true);
            var disabled = SystemAPI.GetComponentLookup<Disabled>(true);
            var triggers = SystemAPI.GetBufferLookup<PyTriggerEvent>(true);
            var contacts = SystemAPI.GetBufferLookup<PyContactEvent>(true);
            state.Dependency.Complete();
            foreach (var (binding, surface) in SystemAPI.Query<RefRO<BondPySurface>>().WithAll<PyBody>().WithEntityAccess())
            {
                var rule = binding.ValueRO;
                int owner = units.TryGetComponent(surface, out var own) ? own.Index : -1;
                if (rule.Enter == EdgeKind.TriggerEnter && triggers.TryGetBuffer(surface, out var events))
                {
                    for (int i = 0; i < events.Length; i++)
                    {
                        var transition = events[i];
                        Deliver(driver, units, bodies, disabled, rule, owner, transition.Other, transition.Kind);
                    }
                }
                else if (rule.Enter == EdgeKind.ContactEnter && contacts.TryGetBuffer(surface, out var hits))
                {
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var transition = hits[i];
                        Deliver(driver, units, bodies, disabled, rule, owner, transition.Other, transition.Kind);
                    }
                }
            }
        }

        static void Deliver(IBondSceneReactions driver, ComponentLookup<BondUnit> units, ComponentLookup<PyBody> bodies,
            ComponentLookup<Disabled> disabled, BondPySurface rule, int owner, Entity other, byte kind)
        {
            if (!bodies.HasComponent(other) || disabled.HasComponent(other) ||
                !units.TryGetComponent(other, out var unit) || unit.Index < 0) return;
            if (kind == ContactKind.Enter)
                driver.React(unit.Index, rule.Enter, rule.Id, owner);
            else if (kind == ContactKind.Leave)
                driver.React(unit.Index, rule.Enter == EdgeKind.TriggerEnter ? EdgeKind.TriggerLeave : EdgeKind.ContactLeave, rule.Id, owner);
        }
    }
}
