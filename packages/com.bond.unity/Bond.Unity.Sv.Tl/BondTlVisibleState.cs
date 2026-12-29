using System;
using Tl.Unity;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
#if BOND_TL_MOTION
using Tl.Pack.Motion;
#endif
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
#if BOND_TL_MOTION
        public Pose Pose;
        public Tint Tint;
        public bool HasPose;
        public bool HasTint;
#endif
#if BOND_URP
        public URPMaterialPropertyBaseColor Colour;
        public bool HasColour;
#endif
        public bool HasMatrix;
        public bool Hidden;
    }

    struct BondTlVisibleState : IDisposable
    {
        NativeList<BondTlVisible> saved;

        public static EntityQuery Query(EntityManager manager) =>
            manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<BondUnit>(), ComponentType.ReadOnly<Playback>(), ComponentType.ReadWrite<LocalTransform>() },
                Options = EntityQueryOptions.IncludeDisabledEntities
            });

        public void Capture(EntityManager manager, EntityQuery query, BondTlStage stage)
        {
            if (!saved.IsCreated) saved = new NativeList<BondTlVisible>(16, Allocator.Persistent);
            saved.Clear();
            query.CompleteDependency();
            manager.CompleteDependencyBeforeRO<PostTransformMatrix>();
#if BOND_TL_MOTION
            manager.CompleteDependencyBeforeRO<Pose>();
            manager.CompleteDependencyBeforeRO<Tint>();
            var poses = manager.GetComponentTypeHandle<Pose>(true);
            var tints = manager.GetComponentTypeHandle<Tint>(true);
#endif
#if BOND_URP
            manager.CompleteDependencyBeforeRO<URPMaterialPropertyBaseColor>();
            var colours = manager.GetComponentTypeHandle<URPMaterialPropertyBaseColor>(true);
#endif
            var entities = manager.GetEntityTypeHandle();
            var units = manager.GetComponentTypeHandle<BondUnit>(true);
            var disabled = manager.GetComponentTypeHandle<Disabled>(true);
            var transforms = manager.GetComponentTypeHandle<LocalTransform>(true);
            var matrices = manager.GetComponentTypeHandle<PostTransformMatrix>(true);
            using NativeArray<ArchetypeChunk> chunks = query.ToArchetypeChunkArray(Allocator.Temp);
            foreach (ArchetypeChunk chunk in chunks)
            {
                NativeArray<Entity> ids = chunk.GetNativeArray(entities);
                NativeArray<BondUnit> bindings = chunk.GetNativeArray(ref units);
                bool hidden = chunk.Has(ref disabled);
                NativeArray<LocalTransform> places = chunk.GetNativeArray(ref transforms);
                bool hasMatrix = chunk.Has(ref matrices);
                NativeArray<PostTransformMatrix> shapes = hasMatrix ? chunk.GetNativeArray(ref matrices) : default;
#if BOND_TL_MOTION
                bool hasPose = chunk.Has(ref poses), hasTint = chunk.Has(ref tints);
                NativeArray<Pose> stances = hasPose ? chunk.GetNativeArray(ref poses) : default;
                NativeArray<Tint> shades = hasTint ? chunk.GetNativeArray(ref tints) : default;
#endif
#if BOND_URP
                bool hasColour = chunk.Has(ref colours);
                NativeArray<URPMaterialPropertyBaseColor> paints = hasColour ? chunk.GetNativeArray(ref colours) : default;
#endif
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity bound = ids[i];
                    if (!stage.IsBound(bindings[i].Index, bound)) continue;
                    saved.Add(new BondTlVisible
                    {
                        Entity = bound,
                        Hidden = hidden,
                        Transform = places[i],
                        HasMatrix = hasMatrix,
                        Matrix = hasMatrix ? shapes[i] : default,
#if BOND_TL_MOTION
                        HasPose = hasPose,
                        Pose = hasPose ? stances[i] : default,
                        HasTint = hasTint,
                        Tint = hasTint ? shades[i] : default,
#endif
#if BOND_URP
                        HasColour = hasColour,
                        Colour = hasColour ? paints[i] : default,
#endif
                    });
                }
            }
        }

        public readonly bool PlayersExist(EntityManager manager)
        {
            if (!saved.IsCreated) return true;
            for (int i = 0; i < saved.Length; i++)
                if (!manager.Exists(saved[i].Entity) || !manager.HasBuffer<Playback>(saved[i].Entity)) return false;
            return true;
        }

        public readonly void Restore(EntityManager manager)
        {
            if (!saved.IsCreated) return;
            for (int i = 0; i < saved.Length; i++)
            {
                BondTlVisible was = saved[i];
                if (!manager.Exists(was.Entity)) continue;
                if (manager.HasComponent<Disabled>(was.Entity) != was.Hidden)
                {
                    if (was.Hidden) manager.AddComponent<Disabled>(was.Entity);
                    else manager.RemoveComponent<Disabled>(was.Entity);
                }
                if (!manager.HasComponent<LocalTransform>(was.Entity)) continue;
                manager.SetComponentData(was.Entity, was.Transform);
                if (was.HasMatrix && manager.HasComponent<PostTransformMatrix>(was.Entity)) manager.SetComponentData(was.Entity, was.Matrix);
#if BOND_TL_MOTION
                if (was.HasPose && manager.HasComponent<Pose>(was.Entity)) manager.SetComponentData(was.Entity, was.Pose);
                if (was.HasTint && manager.HasComponent<Tint>(was.Entity)) manager.SetComponentData(was.Entity, was.Tint);
#endif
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
