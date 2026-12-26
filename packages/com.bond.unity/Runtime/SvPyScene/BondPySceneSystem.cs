using global::Py;
using global::Py.Unity;
using Unity.Collections;
using Unity.Entities;

namespace Bond.Unity.Sv.PyScene
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PyTriggerEventSystem))]
    public partial struct BondPySceneSystem : ISystem
    {
        EntityQuery drivers;
        EntityQuery worlds;
        EntityQuery surfaces;
        EntityTypeHandle surfaceEntities;
        ComponentTypeHandle<BondPySurface> surfaceRules;
        ComponentLookup<BondUnit> units;
        ComponentLookup<PyBody> bodies;
        ComponentLookup<Disabled> disabled;
        BufferLookup<PyTriggerEvent> triggers;
        BufferLookup<PyContactEvent> contacts;

        public void OnCreate(ref SystemState state)
        {
            drivers = state.GetEntityQuery(ComponentType.ReadOnly<BondSvHandle>());
            worlds = state.GetEntityQuery(ComponentType.ReadOnly<PyWorld>());
            surfaces = state.GetEntityQuery(ComponentType.ReadOnly<BondPySurface>(), ComponentType.ReadOnly<PyBody>());
            surfaceEntities = state.GetEntityTypeHandle();
            surfaceRules = state.GetComponentTypeHandle<BondPySurface>(true);
            units = state.GetComponentLookup<BondUnit>(true);
            bodies = state.GetComponentLookup<PyBody>(true);
            disabled = state.GetComponentLookup<Disabled>(true);
            triggers = state.GetBufferLookup<PyTriggerEvent>(true);
            contacts = state.GetBufferLookup<PyContactEvent>(true);
            state.RequireForUpdate(drivers);
            state.RequireForUpdate(worlds);
            state.RequireForUpdate(surfaces);
            state.RequireForUpdate<BondUnit>();
        }

        public unsafe void OnUpdate(ref SystemState state)
        {
            if (drivers.CalculateEntityCount() != 1 || worlds.CalculateEntityCount() != 1 ||
                worlds.GetSingleton<PyWorld>().Value == null) return;
            var handle = drivers.GetSingleton<BondSvHandle>();
            if (BondSvEntities.DriverOf(handle) is not IBondSceneReactions driver || !driver.Listening) return;

            state.Dependency.Complete();
            surfaceEntities.Update(ref state);
            surfaceRules.Update(ref state);
            units.Update(ref state);
            bodies.Update(ref state);
            disabled.Update(ref state);
            triggers.Update(ref state);
            contacts.Update(ref state);

            using var chunks = surfaces.ToArchetypeChunkArray(Allocator.Temp);
            for (int c = 0; c < chunks.Length; c++)
            {
                var chunk = chunks[c];
                var entities = chunk.GetNativeArray(surfaceEntities);
                var rules = chunk.GetComponentDataPtrRO(ref surfaceRules);
                for (int s = 0; s < chunk.Count; s++)
                {
                    var surface = entities[s];
                    var rule = rules[s];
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
