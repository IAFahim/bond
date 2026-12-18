using System;
using Tl.Unity;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
#if BOND_URP
using Unity.Rendering;
#endif

namespace Bond.Unity.Sv.Tl
{
    struct BondTlVisible
    {
        public Entity Entity;
        public LocalTransform Transform;
        public PostTransformMatrix Matrix;
#if BOND_URP
        public URPMaterialPropertyBaseColor Colour;
        public bool HasColour;
#endif
        public bool HasMatrix;
    }

    struct BondTlVisibleState : IDisposable
    {
        NativeList<BondTlVisible> saved;

        public static EntityQuery Query(EntityManager manager) =>
            manager.CreateEntityQuery(ComponentType.ReadOnly<Playback>(), ComponentType.ReadWrite<LocalTransform>());

        public void Capture(EntityManager manager, EntityQuery query)
        {
            if (!saved.IsCreated) saved = new NativeList<BondTlVisible>(16, Allocator.Persistent);
            saved.Clear();
            query.CompleteDependency();
            manager.CompleteDependencyBeforeRO<PostTransformMatrix>();
#if BOND_URP
            manager.CompleteDependencyBeforeRO<URPMaterialPropertyBaseColor>();
            var colours = manager.GetComponentTypeHandle<URPMaterialPropertyBaseColor>(true);
#endif
            var entities = manager.GetEntityTypeHandle();
            var transforms = manager.GetComponentTypeHandle<LocalTransform>(true);
            var matrices = manager.GetComponentTypeHandle<PostTransformMatrix>(true);
            using NativeArray<ArchetypeChunk> chunks = query.ToArchetypeChunkArray(Allocator.Temp);
            foreach (ArchetypeChunk chunk in chunks)
            {
                NativeArray<Entity> ids = chunk.GetNativeArray(entities);
                NativeArray<LocalTransform> places = chunk.GetNativeArray(ref transforms);
                bool hasMatrix = chunk.Has(ref matrices);
                NativeArray<PostTransformMatrix> shapes = hasMatrix ? chunk.GetNativeArray(ref matrices) : default;
#if BOND_URP
                bool hasColour = chunk.Has(ref colours);
                NativeArray<URPMaterialPropertyBaseColor> paints = hasColour ? chunk.GetNativeArray(ref colours) : default;
#endif
                for (int i = 0; i < chunk.Count; i++)
                    saved.Add(new BondTlVisible
                    {
                        Entity = ids[i],
                        Transform = places[i],
                        HasMatrix = hasMatrix,
                        Matrix = hasMatrix ? shapes[i] : default,
#if BOND_URP
                        HasColour = hasColour,
                        Colour = hasColour ? paints[i] : default,
#endif
                    });
            }
        }

        public readonly void Restore(EntityManager manager)
        {
            if (!saved.IsCreated) return;
            for (int i = 0; i < saved.Length; i++)
            {
                BondTlVisible was = saved[i];
                if (!manager.Exists(was.Entity) || !manager.HasComponent<LocalTransform>(was.Entity)) continue;
                manager.SetComponentData(was.Entity, was.Transform);
                if (was.HasMatrix && manager.HasComponent<PostTransformMatrix>(was.Entity)) manager.SetComponentData(was.Entity, was.Matrix);
#if BOND_URP
                if (was.HasColour && manager.HasComponent<URPMaterialPropertyBaseColor>(was.Entity)) manager.SetComponentData(was.Entity, was.Colour);
#endif
            }
        }

        public void Dispose()
        {
            if (saved.IsCreated) saved.Dispose();
        }
    }
}
