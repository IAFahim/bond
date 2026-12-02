using System;
using System.Collections.Generic;
using System.Globalization;
using Gi.Entities;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace Bond.Influence.Playground
{
    public sealed class BondInfluencePlayerSmoke : MonoBehaviour
    {
        public const string SecondsArg = "-bondInfluenceSmokeSeconds";
        public const float GameSecondsPerRealSecond = 4f;

        public float GameSeconds = 40f;

        private float _startedAt = float.NaN;
        private int _followers;
        private int _strongestGain;
        private float _medianAtStart = float.NaN;
        private float _medianWhilePulling = float.NaN;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HookFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != SecondsArg) continue;
                if (!float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0f) return;
                var smoke = new GameObject("BondInfluencePlayerSmoke").AddComponent<BondInfluencePlayerSmoke>();
                smoke.GameSeconds = seconds;
                DontDestroyOnLoad(smoke.gameObject);
                return;
            }
        }

        private void Update()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;

            var entities = world.EntityManager;
            using var leaders = entities.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<GiEmitter>(), ComponentType.ReadOnly<LocalTransform>() },
                Options = EntityQueryOptions.IgnoreComponentEnabledState,
            });
            using var followers = entities.CreateEntityQuery(ComponentType.ReadOnly<BondFollower>(), ComponentType.ReadOnly<LocalTransform>());
            if (leaders.IsEmpty || followers.IsEmpty)
            {
                if (Time.realtimeSinceStartup > 120f) Finish("error=no-leader-or-followers", 3);
                return;
            }

            if (float.IsNaN(_startedAt))
            {
                _startedAt = Time.time;
                Time.timeScale = GameSecondsPerRealSecond;
            }

            using var leaderEntities = leaders.ToEntityArray(Allocator.Temp);
            var leader = leaderEntities[0];
            var gain = (int)entities.GetComponentData<GiEmitter>(leader).Gain;
            var median = MedianDistance(entities.GetComponentData<LocalTransform>(leader).Position.xz, followers);
            _followers = math.max(_followers, followers.CalculateEntityCount());
            if (gain > 0 && float.IsNaN(_medianAtStart)) _medianAtStart = median;
            if (gain >= _strongestGain && gain > 0)
            {
                _strongestGain = gain;
                _medianWhilePulling = median;
            }

            if (Time.time - _startedAt < GameSeconds) return;

            var gathered = _medianWhilePulling < _medianAtStart * 0.6f;
            var burst = BurstRan();
            Finish(string.Format(CultureInfo.InvariantCulture,
                "followers={0} gain_max={1} median_start={2:F1} median_pulling={3:F1} gathered={4} burst={5} clr={6}",
                _followers, _strongestGain, _medianAtStart, _medianWhilePulling, gathered ? "yes" : "no", burst ? "ON" : "FALLBACK", Environment.Version),
                gathered && burst ? 0 : 2);
        }

        private void Finish(string result, int exitCode)
        {
            Debug.Log("BOND_INFLUENCE_SMOKE " + result);
            Time.timeScale = 1f;
            enabled = false;
            Application.Quit(exitCode);
        }

        private static float MedianDistance(float2 leader, EntityQuery followers)
        {
            using var places = followers.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var distances = new List<float>(places.Length);
            foreach (var place in places) distances.Add(math.distance(place.Position.xz, leader));
            distances.Sort();
            return distances[distances.Count / 2];
        }

        private static bool BurstRan()
        {
            using var probe = new NativeArray<int>(1, Allocator.TempJob);
            new BondInfluenceBurstProbeJob { Probe = probe }.Run();
            return probe[0] == 1;
        }
    }

    [BurstCompile]
    public struct BondInfluenceBurstProbeJob : IJob
    {
        public NativeArray<int> Probe;

        public void Execute()
        {
            Probe[0] = 1;
            MarkManaged(ref Probe);
        }

        [BurstDiscard]
        private static void MarkManaged(ref NativeArray<int> probe)
        {
            probe[0] = 2;
        }
    }
}
