using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Bond.Influence.Playground.Editor;
using Bond.Unity.Sv;
using Bond.Unity.SvLego;
using NUnit.Framework;
using Tl.Pack.Influence;
using Tl.Unity;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Bond.Influence.Playground.Tests
{
    public sealed class BondInfluenceBondTests
    {
        const int Leader = BondInfluenceBondBuilder.LeaderUnit;
        const int Walk = 16;
        const int Push = -32;

        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void DestroyWhatTheTestMade()
        {
            foreach (Object o in made)
                if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        T Made<T>(T o) where T : Object
        {
            made.Add(o);
            return o;
        }

        TimelineAsset Aura(string name, int gain, double seconds)
        {
            var timeline = Made(ScriptableObject.CreateInstance<TimelineAsset>());
            timeline.name = name;
            BondInfluenceBondBuilder.FillAura(timeline, gain, seconds);
            return timeline;
        }

        sealed class Stage : IDisposable
        {
            public readonly World World;
            readonly BlobAssetStore store = new BlobAssetStore(128);

            public Stage(GameObject root)
            {
                World = new World("BondInfluenceBond", WorldFlags.Game);
                Assembly hybrid = typeof(BakingSystem).Assembly;
                Type utility = hybrid.GetType("Unity.Entities.BakingUtility", true);
                Type flags = utility.GetNestedType("BakingFlags", BindingFlags.Public | BindingFlags.NonPublic);
                object settings = Activator.CreateInstance(hybrid.GetType("Unity.Entities.BakingSettings", true), Enum.Parse(flags, "AssignName"), store);
                utility.GetMethod("BakeGameObjects", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    .Invoke(null, new object[] { World, new[] { root }, settings });
                DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(World, DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default)
                    .Where(t => t == typeof(FixedStepSimulationSystemGroup) ||
                        t == typeof(BeginFixedStepSimulationEntityCommandBufferSystem) ||
                        t == typeof(EndFixedStepSimulationEntityCommandBufferSystem) ||
                        t.Assembly.GetName().Name.StartsWith("Tl.", StringComparison.Ordinal)).ToList());
                World.GetExistingSystemManaged<InitializationSystemGroup>().Update();
            }

            public void Dispose()
            {
                World.Dispose();
                store.Dispose();
            }
        }

        [Test]
        public void ARulePlaysScatterOnTheLeaderAndItsPullTurnsToAPushUntilScatterEnds()
        {
            var settings = Made(ScriptableObject.CreateInstance<BondSvLegoWorldSettings>());
            settings.StepsPerSecond = 20;
            var leader = Made(new GameObject("Leader"));
            var director = leader.AddComponent<PlayableDirector>();
            director.playOnAwake = false;
            director.playableAsset = Aura("Leader Timeline", Walk, 30.0);
            leader.AddComponent<TlAlsoPlays>().Timelines.Add(Aura("Scatter", Push, 1.0));
            var unit = leader.AddComponent<BondUnitAuthoring>();
            unit.WorldSettings = settings;
            unit.Unit = Leader;

            using var stage = new Stage(leader);
            using var s = new BondSvLegoSession(settings, stage.World);
            CollectionAssert.AreEqual(new[] { "Leader Timeline", "Scatter" }, s.SceneClips);
            Assert.That(s.TryGetSceneEntity(Leader, out Entity entity), Is.True);
            int Pull()
            {
                stage.World.EntityManager.CompleteAllTrackedJobs();
                return stage.World.EntityManager.GetComponentData<Emission>(entity).AuraGain;
            }

            Assert.That(s.Say("play_tl", Leader, BondSceneClips.FirstId + s.SceneClips.ToList().IndexOf("Leader Timeline"), 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 4; i++) s.Step();
            Assert.That(Pull(), Is.EqualTo(Walk), "a verb started the Leader's timeline and its pull");

            Assert.That(s.ArmRule(BondInfluenceBondBuilder.StarterRule).Verdict, Is.EqualTo(Verdict.Accepted), s.CheckRule(BondInfluenceBondBuilder.StarterRule).Summary);
            s.PressInput("HitButton", Leader);
            for (int i = 0; i < 4; i++) s.Step();
            Assert.That(Pull(), Is.EqualTo(Walk + Push), "Scatter's push adds to the walk's pull while it plays");
            for (int i = 0; i < 24; i++) s.Step();
            Assert.That(Pull(), Is.EqualTo(Walk), "the pull is back when Scatter ends");
        }
    }
}
