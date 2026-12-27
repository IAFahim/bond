using global::Py;
using global::Py.Unity;
using Unity.Collections;
using Unity.Entities;

namespace Bond.Unity.Sv.PyScene
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PyStepSystem))]
    public partial struct BondPySceneSystem : ISystem, ISystemStartStop
    {
        struct Binding
        {
            public Entity Entity;
            public int Unit;
            public BondPySurface Surface;
        }

        struct Route
        {
            public Entity Surface;
            public Entity Actor;
            public int Unit;
            public int Owner;
            public ushort Id;
            public EdgeKind Enter;
        }

        EntityQuery drivers;
        EntityQuery worlds;
        EntityQuery participants;
        EntityTypeHandle entities;
        ComponentTypeHandle<PyBody> bodies;
        ComponentTypeHandle<BondUnit> units;
        ComponentTypeHandle<BondPySurface> surfaces;
        NativeHashMap<int, Binding> bindings;
        NativeHashMap<ulong, Route> active;
        Entity listener;
        int generation;
        long tick;

        public void OnCreate(ref SystemState state)
        {
            drivers = state.GetEntityQuery(ComponentType.ReadOnly<BondSvHandle>());
            worlds = state.GetEntityQuery(ComponentType.ReadOnly<PyWorld>());
            participants = state.GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<PyBody>() },
                Any = new[] { ComponentType.ReadOnly<BondUnit>(), ComponentType.ReadOnly<BondPySurface>() }
            });
            entities = state.GetEntityTypeHandle();
            bodies = state.GetComponentTypeHandle<PyBody>(true);
            units = state.GetComponentTypeHandle<BondUnit>(true);
            surfaces = state.GetComponentTypeHandle<BondPySurface>(true);
            state.RequireForUpdate(drivers);
            state.RequireForUpdate(worlds);
            state.RequireForUpdate(state.GetEntityQuery(ComponentType.ReadOnly<BondPySurface>(), ComponentType.ReadOnly<PyBody>()));
            state.RequireForUpdate(state.GetEntityQuery(ComponentType.ReadOnly<BondUnit>(), ComponentType.ReadOnly<PyBody>()));
        }

        public void OnStartRunning(ref SystemState state)
        {
            bindings = new NativeHashMap<int, Binding>(16, Allocator.Persistent);
            active = new NativeHashMap<ulong, Route>(16, Allocator.Persistent);
        }

        public void OnStopRunning(ref SystemState state)
        {
            bindings.Dispose();
            active.Dispose();
        }

        public void OnDestroy(ref SystemState state)
        {
            if (bindings.IsCreated) bindings.Dispose();
            if (active.IsCreated) active.Dispose();
        }

        public unsafe void OnUpdate(ref SystemState state)
        {
            if (drivers.CalculateEntityCount() != 1 || worlds.CalculateEntityCount() != 1 ||
                BondSvEntities.DriverOf(drivers.GetSingleton<BondSvHandle>()) is not IBondSceneReactions driver || !driver.Listening)
            {
                active.Clear();
                return;
            }

            state.Dependency.Complete();
            var py = worlds.GetSingleton<PyWorld>();
            if (py.Value == null)
            {
                active.Clear();
                return;
            }
            long step = py.Value->Tick;
            var handle = drivers.GetSingletonEntity();
            if (generation == py.Generation && tick == step) return;
            if (generation != py.Generation || listener != handle || tick + 1 != step)
                active.Clear();
            generation = py.Generation;
            listener = handle;
            tick = step;
            if (py.Value->Transitions.Length == 0) return;

            Bind(ref state, py.Value);
            for (int i = 0; i < py.Value->Transitions.Length; i++)
            {
                ref readonly var edge = ref py.Value->Events[py.Value->Transitions[i]];
                var expected = edge.IsTrigger != 0 ? EdgeKind.TriggerEnter : EdgeKind.ContactEnter;
                Deliver(driver, edge.BodyA, edge.BodyB, expected, edge.Kind);
                Deliver(driver, edge.BodyB, edge.BodyA, expected, edge.Kind);
            }
        }

        unsafe void Bind(ref SystemState state, global::Py.World* world)
        {
            bindings.Clear();
            entities.Update(ref state);
            bodies.Update(ref state);
            units.Update(ref state);
            surfaces.Update(ref state);
            using var chunks = participants.ToArchetypeChunkArray(Allocator.Temp);
            foreach (var chunk in chunks)
            {
                var members = chunk.GetNativeArray(entities);
                var ids = chunk.GetComponentDataPtrRO(ref bodies);
                var links = chunk.Has(ref units) ? chunk.GetComponentDataPtrRO(ref units) : null;
                var rules = chunk.Has(ref surfaces) ? chunk.GetComponentDataPtrRO(ref surfaces) : null;
                for (int i = 0; i < chunk.Count; i++)
                {
                    int id = ids[i].Id;
                    if ((uint)id >= (uint)world->Bodies.Length || !world->Bodies.Ptr[id].IsAlive) continue;
                    bindings.Add(id, new Binding
                    {
                        Entity = members[i],
                        Unit = links == null ? -1 : links[i].Index,
                        Surface = rules == null ? default : rules[i]
                    });
                }
            }
        }

        void Deliver(IBondSceneReactions driver, int source, int target, EdgeKind enter, byte kind)
        {
            ulong key = ((ulong)(uint)source << 32) | (uint)target;
            if (kind == ContactKind.Leave)
            {
                if (!active.TryGetValue(key, out var prior)) return;
                active.Remove(key);
                if (bindings.TryGetValue(source, out var surface) && bindings.TryGetValue(target, out var unit) &&
                    surface.Entity == prior.Surface && unit.Entity == prior.Actor && unit.Unit == prior.Unit &&
                    surface.Unit == prior.Owner && surface.Surface.Id == prior.Id && surface.Surface.Enter == prior.Enter && prior.Enter == enter)
                    driver.React(prior.Unit, enter == EdgeKind.TriggerEnter ? EdgeKind.TriggerLeave : EdgeKind.ContactLeave, prior.Id, prior.Owner);
                return;
            }
            if (kind != ContactKind.Enter || !bindings.TryGetValue(source, out var sender) || sender.Surface.Enter != enter ||
                !bindings.TryGetValue(target, out var recipient) || recipient.Unit < 0) return;
            active[key] = new Route
            {
                Surface = sender.Entity, Actor = recipient.Entity, Unit = recipient.Unit, Owner = sender.Unit, Id = sender.Surface.Id, Enter = enter
            };
            driver.React(recipient.Unit, enter, sender.Surface.Id, sender.Unit);
        }
    }
}
