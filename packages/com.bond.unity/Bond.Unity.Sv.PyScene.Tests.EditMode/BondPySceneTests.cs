using System;
using System.Collections.Generic;
using System.Reflection;
using Bond.Unity.Sv;
using Bond.Unity.Sv.PyScene;
using Bond.Unity.SvLego;
using PyBodyMode = global::Py.Unity.PyBodyMode;
using Q = global::Py.Q;
using V3 = global::Py.V3;
using CollisionResponse = global::Py.CollisionResponse;
using global::Py.Unity;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using UnityEngine;
using Object = UnityEngine.Object;
using World = global::Unity.Entities.World;

namespace Bond.Unity.SvPySceneTests
{
    public sealed class BondPySceneTests
    {
        readonly List<Object> created = new List<Object>();
        readonly List<GameObject> roots = new List<GameObject>();
        World world;
        BlobAssetStore store;
        BondSvLegoSession session;
        Entity published;
        Entity unit;
        Entity surface;
        SystemHandle bootstrap;
        SystemHandle spawn;
        SystemHandle step;
        SystemHandle react;
        double elapsed;

        T Asset<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            created.Add(asset);
            return asset;
        }

        GameObject Root(string name)
        {
            var root = new GameObject(name);
            roots.Add(root);
            return root;
        }

        void Bake(bool trigger)
        {
            world = new World("Bond py SubScene", WorldFlags.Game);
            store = new BlobAssetStore(128);
            var settings = Asset<BondSvLegoWorldSettings>();
            var physics = Asset<PyWorldAsset>();
            physics.Gravity = Vector3.zero;
            Root("World").AddComponent<PyWorldAuthoring>().Settings = physics;

            var floor = Root("Surface");
            var material = Asset<PyBodyAsset>();
            material.Mode = PyBodyMode.Static;
            material.Response = trigger ? CollisionResponse.RaiseTriggerEvents : CollisionResponse.CollideRaiseEvents;
            floor.AddComponent<PyBodyAuthoring>().Body = material;
            floor.AddComponent<BondPySurfaceAuthoring>().RuleName = trigger ? "Pad" : "Ground";

            var player = Root("Cast");
            player.transform.position = Vector3.up * 4;
            var body = Asset<PyBodyAsset>();
            body.Mode = PyBodyMode.Dynamic;
            player.AddComponent<PyBodyAuthoring>().Body = body;
            var link = player.AddComponent<BondUnitAuthoring>();
            link.WorldSettings = settings;
            link.Unit = 1;

            Assembly hybrid = typeof(BakingSystem).Assembly;
            Type utility = hybrid.GetType("Unity.Entities.BakingUtility", true);
            Type flags = utility.GetNestedType("BakingFlags", BindingFlags.Public | BindingFlags.NonPublic);
            object config = Activator.CreateInstance(hybrid.GetType("Unity.Entities.BakingSettings", true), Enum.Parse(flags, "AssignName"), store);
            utility.GetMethod("BakeGameObjects", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(null, new object[] { world, roots.ToArray(), config });

            var manager = world.EntityManager;
            using var actors = manager.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>(), ComponentType.ReadOnly<PyBodyDefinition>());
            using var surfaces = manager.CreateEntityQuery(ComponentType.ReadOnly<BondPySurface>(), ComponentType.ReadOnly<PyBodyDefinition>());
            unit = actors.GetSingletonEntity();
            surface = surfaces.GetSingletonEntity();
            session = new BondSvLegoSession(settings, world);
            published = BondSvEntities.Publish(manager, session.Driver);
            bootstrap = world.GetOrCreateSystem<PyWorldBootstrapSystem>();
            spawn = world.GetOrCreateSystem<PyBodySpawnSystem>();
            step = world.GetOrCreateSystem<PyStepSystem>();
            react = world.GetOrCreateSystem<BondPySceneSystem>();
            session.Step();
        }

        [TearDown]
        public void Close()
        {
            if (world != null && world.IsCreated)
            {
                if (published != Entity.Null) BondSvEntities.Unpublish(world.EntityManager, published);
                session?.Dispose();
                world.Dispose();
                store.Dispose();
            }
            foreach (var root in roots) Object.DestroyImmediate(root);
            foreach (var asset in created) Object.DestroyImmediate(asset);
            roots.Clear();
            created.Clear();
            published = Entity.Null;
            session = null;
            elapsed = 0;
        }

        void Physics()
        {
            const float delta = 1f / 60f;
            elapsed += delta;
            world.SetTime(new TimeData(elapsed, delta));
            bootstrap.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            step.Update(world.Unmanaged);
            react.Update(world.Unmanaged);
            world.EntityManager.CompleteAllTrackedJobs();
        }

        unsafe void MoveSurface(float height)
        {
            var manager = world.EntityManager;
            using var worlds = manager.CreateEntityQuery(ComponentType.ReadOnly<PyWorld>());
            var py = worlds.GetSingleton<PyWorld>();
            int id = manager.GetComponentData<PyBody>(surface).Id;
            py.Value->SetStaticPose(id, new global::Py.Pose(Q.Identity, new V3(0, height, 0)));
        }

        void Arm(string when, int amount)
        {
            Assert.That(session.ArmRule("WHEN " + when + " THEN boost_power " + amount + " for 120 frames").Verdict,
                Is.EqualTo(Verdict.Accepted), when);
            session.Step();
        }

        void Expect(params EdgeKind[] expected)
        {
            session.Step();
            var actual = new List<EdgeKind>();
            foreach (var edge in session.Driver.LastEdges)
            {
                if ((byte)edge.Kind < (byte)EdgeKind.ContactEnter || (byte)edge.Kind > (byte)EdgeKind.TriggerLeave) continue;
                Assert.That(edge.Slot, Is.EqualTo((uint)session.Units[1].Slot));
                Assert.That(edge.Id, Is.Zero);
                actual.Add(edge.Kind);
            }
            Assert.That(actual, Is.EqualTo(expected));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BakedSceneFiresOnlyTheArmedRuleOnTheBoundUnitOncePerTransition(bool trigger)
        {
            Bake(trigger);
            Arm("trigger Pad entered", 20);
            Arm("touch Ground starts", 30);
            int power = session.Power(1);
            int untouched = session.Power(0);
            Physics();
            Expect();
            MoveSurface(3.99f);
            Physics();
            Physics();
            Expect(trigger ? EdgeKind.TriggerEnter : EdgeKind.ContactEnter);
            Expect();
            Assert.That(session.Power(1), Is.EqualTo(power + (trigger ? 20 : 30)));
            Assert.That(session.Power(0), Is.EqualTo(untouched));
            MoveSurface(0);
            Physics();
            Expect(trigger ? EdgeKind.TriggerLeave : EdgeKind.ContactLeave);
            Expect();
            Assert.That(session.Power(1), Is.EqualTo(power + (trigger ? 20 : 30)));
            Assert.That(session.RewindAndReplay(4), Is.True);
            Assert.That(session.Power(1), Is.EqualTo(power + (trigger ? 20 : 30)));
        }

        [Test]
        public void DespawnReuseAndRemovedBindingsCannotRetargetALeave()
        {
            Bake(true);
            var manager = world.EntityManager;
            var replacement = manager.Instantiate(unit);
            manager.SetComponentData(replacement, new BondUnit { Index = 2 });
            manager.SetEnabled(replacement, false);
            Physics();
            int retired = manager.GetComponentData<PyBody>(unit).Id;
            MoveSurface(4);
            Physics();
            Expect(EdgeKind.TriggerEnter);
            manager.DestroyEntity(unit);
            manager.SetEnabled(replacement, true);
            Physics();
            Assert.That(manager.GetComponentData<PyBody>(replacement).Id, Is.EqualTo(retired));
            session.Step();
            foreach (var edge in session.Driver.LastEdges)
                Assert.That(edge.Kind, Is.Not.EqualTo(EdgeKind.TriggerLeave));
            MoveSurface(0);
            Physics();
            session.Step();
            MoveSurface(4);
            Physics();
            session.Step();
            Assert.That(session.Driver.LastEdges.Exists(edge => edge.Kind == EdgeKind.TriggerEnter &&
                edge.Slot == (uint)session.Units[2].Slot), Is.True);
            manager.SetEnabled(replacement, false);
            Physics();
            Expect();
            manager.SetEnabled(replacement, true);
            manager.RemoveComponent<BondUnit>(replacement);
            MoveSurface(0);
            Physics();
            Expect();
            MoveSurface(4);
            Physics();
            Expect();
            manager.AddComponentData(replacement, new BondUnit { Index = 1 });
            manager.RemoveComponent<BondPySurface>(surface);
            MoveSurface(0);
            Physics();
            Expect();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RebindingAUnitDuringContactCannotDeliverAnOldLeaveToTheNewUnit(bool trigger)
        {
            Bake(trigger);
            Physics();
            MoveSurface(3.99f);
            Physics();
            react.Update(world.Unmanaged);
            Expect(trigger ? EdgeKind.TriggerEnter : EdgeKind.ContactEnter);
            var manager = world.EntityManager;
            manager.SetComponentData(unit, new BondUnit { Index = 2 });
            MoveSurface(0);
            Physics();
            Expect();
            manager.SetComponentData(unit, new BondUnit { Index = 1 });
            MoveSurface(3.99f);
            Physics();
            Expect(trigger ? EdgeKind.TriggerEnter : EdgeKind.ContactEnter);
            MoveSurface(0);
            Physics();
            Expect(trigger ? EdgeKind.TriggerLeave : EdgeKind.ContactLeave);
        }

        [Test]
        public void PausingAndRemovingTheLastSurfaceDiscardTransitions()
        {
            Bake(true);
            Physics();
            session.Driver.Paused = true;
            MoveSurface(4);
            Physics();
            session.Driver.Paused = false;
            Physics();
            Expect();
            world.EntityManager.RemoveComponent<BondPySurface>(surface);
            MoveSurface(0);
            Physics();
            Expect();
        }
    }
}
