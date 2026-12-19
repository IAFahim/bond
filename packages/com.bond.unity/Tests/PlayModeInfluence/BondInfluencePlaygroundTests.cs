#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using Gi.Entities;
using Gi.Entities.Authoring;
using Gi.Entities.Presentation;
using NUnit.Framework;
using Tl.Generated;
using Tl.Pack.Influence;
using Tl.Unity;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using EcsWorld = Unity.Entities.World;

namespace Bond.Influence.Playground.Tests
{
    public sealed class BondInfluencePlaygroundTests
    {
        const string ScenePath = "Assets/BondInfluencePlayground/Influence Playground.unity";
        const string CrowdPath = "Assets/BondInfluencePlayground/Crowd/Crowd.asset";
        const string TimelinePath = "Assets/BondInfluencePlayground/Leader/Leader Timeline.playable";
        const string LeaderPullPath = "Assets/BondInfluencePlayground/World/Leader Pull.asset";
        const byte PullLayerKey = 0;
        const float GameSecondsPerRealSecond = 4f;

        sealed class Run
        {
            public EntityManager Entities;
            public Entity Leader;
            public EntityQuery Followers;
            public string WorldName;
        }

        static IEnumerator PlayThePlayground(float realSeconds, Action<Run> everyFrame, Action<Run> once = null)
        {
            var world = EcsWorld.DefaultGameObjectInjectionWorld;
            var entities = world.EntityManager;
            var leaders = entities.CreateEntityQuery(ComponentType.ReadOnly<Emission>(), ComponentType.ReadOnly<GiEmitter>(), ComponentType.ReadOnly<LocalTransform>());
            var followers = entities.CreateEntityQuery(ComponentType.ReadOnly<BondFollower>(), ComponentType.ReadOnly<LocalTransform>());
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            var scene = SceneManager.GetSceneByPath(ScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var streamedBy = Time.realtimeSinceStartup + 90f;
                while ((leaders.CalculateEntityCount() == 0 || followers.CalculateEntityCount() == 0) && Time.realtimeSinceStartup < streamedBy)
                    yield return null;
                Assert.That(leaders.CalculateEntityCount(), Is.EqualTo(1), "the Leader streamed in from the SubScene");
                var run = new Run { Entities = entities, Leader = leaders.ToEntityArray(Allocator.Temp)[0], Followers = followers, WorldName = world.Name };
                once?.Invoke(run);
                Time.timeScale = GameSecondsPerRealSecond;
                var until = Time.realtimeSinceStartup + realSeconds;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    everyFrame(run);
                }
            }
            finally
            {
                Time.timeScale = 1f;
                entities.DestroyEntity(followers);
                unloading = SceneManager.UnloadSceneAsync(scene);
            }
            while (unloading != null && !unloading.isDone) yield return null;

            yield return null;
            yield return null;
        }

        static float MedianDistanceToLeader(Run run)
        {
            var leader = run.Entities.GetComponentData<LocalTransform>(run.Leader).Position.xz;
            using var places = run.Followers.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var distances = new float[places.Length];
            for (var i = 0; i < places.Length; i++)
                distances[i] = math.distance(places[i].Position.xz, leader);
            Array.Sort(distances);
            return distances.Length == 0 ? float.NaN : distances[distances.Length / 2];
        }

        static void SkipUnlessThePlaygroundIsBuilt()
        {
            if (!System.IO.File.Exists(ScenePath))
                Assert.Ignore("The Influence playground is not built in this project (Bond > Build Influence Playground).");
        }

        static BondCrowdSettings Crowd()
        {
            return AssetDatabase.LoadAssetAtPath<BondCrowdSettings>(CrowdPath);
        }

        static Tl_Pack_Influence_AuraClip_TlData PullClip()
        {
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            foreach (var track in timeline.GetOutputTracks())
            foreach (var clip in track.GetClips())
                if (((TlClip)clip.asset).Data is Tl_Pack_Influence_AuraClip_TlData aura)
                    return aura;
            throw new AssertionException("the Leader timeline has no Aura clip");
        }

        static void Save(UnityEngine.Object changed)
        {
            EditorUtility.SetDirty(changed);
            AssetDatabase.SaveAssets();
        }

        [UnityTest]
        public IEnumerator TheLeaderTimelineWalksPullsTheCrowdInAndLeavesMarksInGi()
        {
            SkipUnlessThePlaygroundIsBuilt();
            var crowd = Crowd();
            var fullPull = math.min(PullClip().Gain, BondInfluenceRules.GiGainLimit);
            var pullAtTheLeader = fullPull * AssetDatabase.LoadAssetAtPath<GiStampAsset>(LeaderPullPath).Value;
            var gainsSeen = new HashSet<int>();
            var slopeSensedWhilePulling = 0f;
            var appliedGainsSeen = new HashSet<int>();
            var fieldBeforeAnyMark = 0;
            var lowest = new float2(float.MaxValue);
            var highest = new float2(float.MinValue);
            var followersSeen = 0;
            var marksSent = 0;
            var medianAtStart = float.NaN;
            var medianWhilePulling = float.NaN;
            var fieldWhilePulling = 0;
            var fieldFromMarksAlone = 0;
            var probe = -1;
            var gainAtProbe = 0;
            yield return PlayThePlayground(14f, run =>
            {
                var gain = (int)run.Entities.GetComponentData<GiEmitter>(run.Leader).Gain;
                gainsSeen.Add(gain);
                if (run.Entities.HasComponent<GiSource>(run.Leader) && run.Entities.GetComponentData<GiSource>(run.Leader).Placed)
                    appliedGainsSeen.Add(run.Entities.GetComponentData<GiSource>(run.Leader).Gain);
                var leader = run.Entities.GetComponentData<LocalTransform>(run.Leader).Position.xz;
                lowest = math.min(lowest, leader);
                highest = math.max(highest, leader);
                followersSeen = math.max(followersSeen, run.Followers.CalculateEntityCount());
                if (run.Entities.HasComponent<BondMarksSentToGi>(run.Leader))
                    marksSent = math.max(marksSent, run.Entities.GetComponentData<BondMarksSentToGi>(run.Leader).MarksLeft);
                if (float.IsNaN(medianAtStart) && gain > 0) medianAtStart = MedianDistanceToLeader(run);
                if (gain == fullPull)
                {
                    medianWhilePulling = MedianDistanceToLeader(run);
                    using var sensed = run.Entities.CreateEntityQuery(ComponentType.ReadOnly<GiSensorGradient>()).ToComponentDataArray<GiSensorGradient>(Allocator.Temp);
                    var slopes = 0f;
                    foreach (var follower in sensed) slopes += math.length(follower.Gradient);
                    slopeSensedWhilePulling = sensed.Length == 0 ? 0f : slopes / sensed.Length;
                }

                if (probe >= 0 && GiInspectorBoard.TryTake(probe, out var answer))
                {
                    probe = -1;
                    if (answer.Ok && gainAtProbe >= fullPull / 2) fieldWhilePulling = math.max(fieldWhilePulling, answer.Value);
                    if (answer.Ok && gainAtProbe == fullPull && marksSent == 0) fieldBeforeAnyMark = math.max(fieldBeforeAnyMark, answer.Value);
                    if (answer.Ok && gainAtProbe == 0) fieldFromMarksAlone = math.max(fieldFromMarksAlone, answer.Value);
                }

                var gi = GiInspectorBoard.Find(run.WorldName);
                if (probe < 0 && gi != null && gi.Alive)
                {
                    gainAtProbe = gain;
                    probe = GiInspectorBoard.Request(run.WorldName, new GiProbeRequest { Kind = GiProbeKind.Value, World = gi.GiWorld, Layer = PullLayerKey, X = leader.x, Y = leader.y });
                }
            });

            Debug.Log("influence-playground| followers " + followersSeen + " gains " + string.Join(",", gainsSeen) + " path " + lowest + ".." + highest +
                      " marks " + marksSent + " mean slope sensed " + slopeSensedWhilePulling + " median start " + medianAtStart + " pulling " + medianWhilePulling + " field before any mark " + fieldBeforeAnyMark + " field pulling " + fieldWhilePulling + " marks alone " + fieldFromMarksAlone);
            Assert.That(followersSeen, Is.EqualTo(crowd.Count), "the spawner placed the Crowd settings' Count");
            Assert.That(gainsSeen, Has.Member(0).And.Member(fullPull), "the Aura clip raises the Leader's gain to the clip's Gain and lets it fall to 0");
            Assert.That(gainsSeen.Count, Is.GreaterThanOrEqualTo(5), "the gain follows the clip's envelope, not a switch");
            Assert.That(highest.x - lowest.x, Is.GreaterThan(40f), "the Move clips walk the Leader along the square");
            Assert.That(highest.y - lowest.y, Is.GreaterThan(40f), "the Move clips walk the Leader along the square");
            Assert.That(marksSent, Is.GreaterThanOrEqualTo(3), "the Mark clips reached Gi as pulses");
            Assert.That(medianWhilePulling, Is.LessThan(medianAtStart * 0.6f), "the crowd gathers round the Leader while it pulls");
            Assert.That(appliedGainsSeen, Has.Member(fullPull), "Gi placed the Leader's source at the clip's full gain");
            Assert.That(fieldBeforeAnyMark, Is.InRange(pullAtTheLeader * 9 / 10, pullAtTheLeader), "before any mark, the field under the Leader is its pull: clip Gain times the Leader Pull stamp's Value");
            Assert.That(fieldWhilePulling, Is.GreaterThan(0), "the Leader's pull is in the Gi field under it");
            Assert.That(fieldFromMarksAlone, Is.GreaterThan(0), "a mark stays in the field after the pull has ended");
        }

        [UnityTest]
        public IEnumerator ACrowdSpeedOfZeroLeavesEveryFollowerWhereItSpawned()
        {
            SkipUnlessThePlaygroundIsBuilt();
            var crowd = Crowd();
            var speedBefore = crowd.Speed;
            crowd.Speed = 0f;
            Save(crowd);
            try
            {
                var spawnedAt = new Dictionary<Entity, float3>();
                var furthestMove = 0f;
                yield return PlayThePlayground(3f, run =>
                {
                    foreach (var follower in spawnedAt)
                        furthestMove = math.max(furthestMove, math.distance(run.Entities.GetComponentData<LocalTransform>(follower.Key).Position, follower.Value));
                }, run =>
                {
                    foreach (var follower in run.Followers.ToEntityArray(Allocator.Temp))
                        spawnedAt[follower] = run.Entities.GetComponentData<LocalTransform>(follower).Position;
                });
                Assert.That(spawnedAt.Count, Is.EqualTo(crowd.Count), "the followers spawned");
                Assert.That(furthestMove, Is.EqualTo(0f), "with Speed 0 in the Crowd settings no follower moves");
            }
            finally
            {
                crowd.Speed = speedBefore;
                Save(crowd);
            }
        }

        [UnityTest]
        public IEnumerator TheCrowdCountIsHowManyFollowersSpawn()
        {
            SkipUnlessThePlaygroundIsBuilt();
            var crowd = Crowd();
            var countBefore = crowd.Count;
            crowd.Count = 100;
            Save(crowd);
            try
            {
                var followersSeen = 0;
                yield return PlayThePlayground(1f, run => followersSeen = math.max(followersSeen, run.Followers.CalculateEntityCount()));
                Assert.That(followersSeen, Is.EqualTo(100), "Count 100 in the Crowd settings spawns 100 followers");
            }
            finally
            {
                crowd.Count = countBefore;
                Save(crowd);
            }
        }

        [UnityTest]
        public IEnumerator AnAuraGainOfZeroNeverRaisesTheLeadersPull()
        {
            SkipUnlessThePlaygroundIsBuilt();
            var pull = PullClip();
            var gainBefore = pull.Gain;
            pull.Gain = 0;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(TimelinePath))
                EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            try
            {
                var gainsSeen = new HashSet<int>();
                yield return PlayThePlayground(4f, run => gainsSeen.Add(run.Entities.GetComponentData<GiEmitter>(run.Leader).Gain));
                Assert.That(gainsSeen, Is.EquivalentTo(new[] { 0 }), "with Gain 0 on the Aura clip the Leader never pulls");
            }
            finally
            {
                pull.Gain = gainBefore;
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(TimelinePath))
                    EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
            }
        }
    }
}
#endif
