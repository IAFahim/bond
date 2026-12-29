using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using Bond.Influence.Playground.Editor;
using Gi.Entities;
using Gi.Entities.Authoring;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using EcsWorld = Unity.Entities.World;
using Object = UnityEngine.Object;

namespace Bond.Influence.Playground.Tests
{
    public sealed class BondCrowdBakingTests
    {
        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void DestroyWhatTheTestMade()
        {
            foreach (var made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        sealed class Baked : IDisposable
        {
            public EcsWorld World;
            public BlobAssetStore Store;

            public List<T> All<T>() where T : unmanaged, IComponentData
            {
                using var query = World.EntityManager.CreateEntityQuery(new EntityQueryDesc
                {
                    All = new[] { ComponentType.ReadOnly<T>() },
                    Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities,
                });
                return new List<T>(query.ToComponentDataArray<T>(Allocator.Temp));
            }

            public void Dispose()
            {
                Store.Dispose();
                World.Dispose();
            }
        }

        static Baked Bake(params GameObject[] roots)
        {
            var hybrid = typeof(BakingSystem).Assembly;
            var utility = hybrid.GetType("Unity.Entities.BakingUtility", true);
            var settingsType = hybrid.GetType("Unity.Entities.BakingSettings", true);
            var flagsType = utility.GetNestedType("BakingFlags", BindingFlags.Public | BindingFlags.NonPublic);
            var baked = new Baked { World = new EcsWorld("BondCrowdBake", WorldFlags.Game), Store = new BlobAssetStore(128) };
            var settings = Activator.CreateInstance(settingsType, Enum.ToObject(flagsType, 1u << 2), baked.Store);
            utility.GetMethod("BakeGameObjects", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(null, new object[] { baked.World, roots, settings });
            return baked;
        }

        T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        GiProfile ProfileWithOneLayer(bool writesSensedGradient)
        {
            var profile = Made(ScriptableObject.CreateInstance<GiProfile>());
            profile.Grids.Add(new GiGridEntry { Power = 5, Origin = Vector2.zero, Size = 32f });
            var layer = Made(ScriptableObject.CreateInstance<GiLayerAsset>());
            layer.Owner = profile;
            layer.Kind = GiLayerKind.Persistent;
            profile.Layers.Add(layer);
            if (writesSensedGradient)
                profile.Bindings.Add(new GiBindingEntry { Kind = GiBindingKind.Gradient, Layer = layer, Gradient = GiFieldRef.Of(typeof(GiSensorGradient), nameof(GiSensorGradient.Gradient)) });
            return profile;
        }

        GameObject Follower(BondCrowdSettings crowd, GiProfile profile)
        {
            var follower = Made(new GameObject("Follower"));
            var sensor = follower.AddComponent<GiSensorAuthoring>();
            sensor.Profile = profile;
            sensor.Layer = profile.Layers[0];
            sensor.Gradient = true;
            follower.AddComponent<BondFollowerAuthoring>().Crowd = crowd;
            return follower;
        }

        BondCrowdSettings Crowd(int count, float spawnRadius, uint seed, float speed, float wander, float speedSpread)
        {
            var crowd = Made(ScriptableObject.CreateInstance<BondCrowdSettings>());
            crowd.name = "Test Crowd";
            crowd.Count = count;
            crowd.SpawnRadius = spawnRadius;
            crowd.Seed = seed;
            crowd.Speed = speed;
            crowd.Wander = wander;
            crowd.SpeedSpread = speedSpread;
            return crowd;
        }

        [Test]
        public void TheSpawnerBakesTheCrowdSettingsAndTheFollowerItsSpeedAndWander()
        {
            var crowd = Crowd(7, 3.5f, 9u, 2.5f, 0.2f, 0.1f);
            crowd.FollowerPrefab = Follower(crowd, ProfileWithOneLayer(true));
            var spawner = Made(new GameObject("Crowd")).AddComponent<BondCrowdSpawnerAuthoring>();
            spawner.Crowd = crowd;

            using var baked = Bake(spawner.gameObject, crowd.FollowerPrefab);
            var spawners = baked.All<BondCrowdSpawner>();
            Assert.That(spawners.Count, Is.EqualTo(1));
            Assert.That((spawners[0].Count, spawners[0].SpawnRadius, spawners[0].Seed, spawners[0].SpeedSpread), Is.EqualTo((7, 3.5f, 9u, 0.1f)));
            Assert.That(spawners[0].FollowerPrefab, Is.Not.EqualTo(Entity.Null));
            var followers = baked.All<BondFollower>();
            Assert.That(followers.Count, Is.EqualTo(1));
            Assert.That((followers[0].MetresPerSecond, followers[0].Wander), Is.EqualTo((2.5f, 0.2f)));
            Assert.That(followers[0].Rng, Is.Not.EqualTo(0u), "a zero seed would stall the follower's random drift");
        }

        [Test]
        public void ASpawnerWithoutCrowdSettingsSaysWhatToAssignAndBakesNothing()
        {
            var spawner = Made(new GameObject("Crowd")).AddComponent<BondCrowdSpawnerAuthoring>();
            LogAssert.Expect(LogType.Error, new Regex("Bond Crowd Spawner on 'Crowd' has no Crowd: assign a Bond Crowd Settings asset"));
            using var baked = Bake(spawner.gameObject);
            Assert.That(baked.All<BondCrowdSpawner>(), Is.Empty);
        }

        [Test]
        public void ACrowdWithoutAFollowerPrefabSaysWhatToAssignAndBakesNothing()
        {
            var spawner = Made(new GameObject("Crowd")).AddComponent<BondCrowdSpawnerAuthoring>();
            spawner.Crowd = Crowd(5, 1f, 1u, 1f, 0f, 0f);
            LogAssert.Expect(LogType.Error, new Regex("The Crowd settings 'Test Crowd' have no Follower Prefab: assign one"));
            using var baked = Bake(spawner.gameObject);
            Assert.That(baked.All<BondCrowdSpawner>(), Is.Empty);
        }

        [Test]
        public void AFollowerWithoutAGradientSensorSaysWhatToAddAndBakesNothing()
        {
            var follower = Made(new GameObject("Follower"));
            follower.AddComponent<BondFollowerAuthoring>().Crowd = Crowd(1, 1f, 1u, 1f, 0f, 0f);
            LogAssert.Expect(LogType.Error, new Regex("needs Gi Sensor Authoring with Gradient on"));
            using var baked = Bake(follower);
            Assert.That(baked.All<BondFollower>(), Is.Empty);
        }

        [Test]
        public void TheCrowdInspectorNamesAProfileWithoutTheGradientBindingAndIsQuietWithIt()
        {
            var crowd = Crowd(10, 5f, 1u, 3f, 0.3f, 0.2f);
            crowd.FollowerPrefab = Follower(crowd, ProfileWithOneLayer(false));
            var problems = BondCrowdSettingsEditor.Problems(crowd);
            Assert.That(problems.Count, Is.EqualTo(1));
            Assert.That(problems[0].Problem, Does.Contain("no Gradient binding"));
            Assert.That(problems[0].Severity, Is.EqualTo(MessageType.Error));

            crowd.FollowerPrefab = Follower(crowd, ProfileWithOneLayer(true));
            Assert.That(BondCrowdSettingsEditor.Problems(crowd), Is.Empty);

            crowd.Speed = 0f;
            Assert.That(BondCrowdSettingsEditor.Problems(crowd)[0].Problem, Does.Contain("Speed is 0"));
        }
    }
}
