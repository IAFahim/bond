#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Bond.Unity.SvLego;
using global::Sv.Unity;
using NUnit.Framework;
using Tl.Unity;
using Unity.Entities;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Bond.Unity.Sv.Tl.Tests.PlayMode
{
    public sealed class BondTimelineUnitPlayModeTests
    {
        const string ScenePath = "Assets/BondTimelineUnit/Bond Timeline Unit.unity";
        const int Beast = 2;
        const float Away = 6f;

        static float Z(BondSvLegoPlayground pg)
        {
            Assert.That(pg.TryGetGround(Beast, out Vector3 ground), Is.True);
            return ground.z;
        }

        static IEnumerator Until(System.Func<bool> done, float seconds, string what, System.Func<string> context = null)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                if (Time.realtimeSinceStartup > until)
                    Assert.Fail("waited " + seconds + " s for " + what + (context == null ? "" : "\n" + context()));
                yield return null;
            }
        }

        static string StartContext(BondSvLegoSession session, Entity actor, uint pressed, long fires, long untaken, bool sawInput)
        {
            EntityManager entities = World.DefaultGameObjectInjectionWorld.EntityManager;
            var clock = session.Driver.FindBridge<BondSvTlStageBridge>()?.Stage.Clock;
            int requests = entities.HasBuffer<TimelineRequest>(actor) ? entities.GetBuffer<TimelineRequest>(actor).Length : -1;
            int playbacks = entities.HasBuffer<Playback>(actor) ? entities.GetBuffer<Playback>(actor).Length : -1;
            using EntityQuery tick = entities.CreateEntityQuery(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<TimelineKindTick>() }, Options = EntityQueryOptions.IncludeSystems });
            string dropped = tick.CalculateEntityCount() == 1 ? tick.GetSingleton<TimelineKindTick>().DroppedStarts.ToString() : "unavailable";
            return $"Bond frame {pressed}->{session.Frame}, input observed {sawInput}, fires {session.Bond.Stats.Fires - fires}, " +
                   $"untaken {session.Driver.UntakenOps - untaken}, apply {session.Driver.LastApply}, observe {session.Driver.LastObserve}, " +
                   $"health {session.Health(Beast)}/{session.MaxHealth(Beast)}, tl tick {clock?.Tick}/{clock?.Owed}, " +
                   $"requests {requests}, playbacks {playbacks}, dropped starts {dropped}\n" +
                   string.Join("\n", session.Driver.Trace.TakeLast(20).Select(line => line.Frame + " " + line.Text));
        }

        [UnityTest]
        public IEnumerator ARulePlaysTheDesignersTimelineInTheRealSceneAndRewindPutsItBack()
        {
            if (!System.IO.File.Exists(ScenePath)) Assert.Ignore("The Timeline Unit scene is not built in this project (Bond > Build Timeline Unit Playground).");
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var pg = scene.GetRootGameObjects().Select(g => g.GetComponent<BondSvLegoPlayground>()).Single(p => p != null);
                yield return Until(() => pg.Session != null, 90f, "the SubScene to load and the session to start");
                BondSvLegoSession s = pg.Session;
                CollectionAssert.AreEqual(new[] { "Retreat", "Return" }, s.SceneClips);
                Assert.That(s.TryGetSceneEntity(Beast, out Entity beast), Is.True);
                Assert.That(pg.BodyOf(Beast), Is.Null, "the scene's own object is the body");
                Assert.That(pg.BodyOf(0), Is.Not.Null, "units without an object keep their capsule");
                Assert.That(pg.Panel.Root.Q<DropdownField>("command-timeline").choices, Is.EqualTo(new[] { "Retreat", "Return" }));
                yield return Until(() => s.Frame > 2, 10f, "the first frames");
                Assert.That(pg.UsesEcsWorld, Is.True);
                var manager = World.DefaultGameObjectInjectionWorld.EntityManager;
                using (var handles = manager.CreateEntityQuery(ComponentType.ReadOnly<SvWorldHandle>()))
                {
                    Assert.That(handles.CalculateEntityCount(), Is.EqualTo(1));
                    Assert.That(SvEntities.ClockOf(manager, handles.GetSingletonEntity()), Is.EqualTo(SvClock.RenderFrame),
                        "Loading the Timeline library must keep the Bond world between Apply and Observe.");
                }
                Assert.That(Z(pg), Is.EqualTo(0f).Within(1e-4f));

                pg.Panel.SetRuleText("When HitButton is pressed, if Health is below 50% of MaxHealth, then play_tl Retreat.");
                Assert.That(pg.Panel.ArmRule().Verdict, Is.EqualTo(Verdict.Accepted), pg.Panel.ResultText);
                Assert.That(pg.Panel.ExactText, Is.EqualTo("WHEN input HitButton IF Health < 50% of MaxHealth THEN play_tl Retreat"));

                Assert.That(s.PressInput("HitButton", Beast), Is.True);
                uint pressed = s.Frame;
                yield return Until(() => s.Frame > pressed + 3, 10f, "three frames");
                Assert.That(Z(pg), Is.EqualTo(0f).Within(1e-4f), "a healthy beast stays");

                s.Say("hit", Beast, s.Health(Beast) * 3 / 4, 0, BondSvLegoSession.Designer, 10000);
                yield return Until(() => s.Health(Beast) * 2 < s.MaxHealth(Beast), 10f, "the hit to land");
                Assert.That(s.Health(Beast), Is.GreaterThan(0));

                var edges = new List<string>();
                uint last = s.Frame;
                bool sawInput = false;
                void Listen()
                {
                    if (s.Frame == last) return;
                    Assert.That(s.Frame, Is.EqualTo(last + 1), "no frame was missed");
                    last = s.Frame;
                    foreach (Edge e in s.Driver.LastEdges)
                    {
                        if (e.Kind == EdgeKind.Input) sawInput = true;
                        if (e.Kind == EdgeKind.ClipStart || e.Kind == EdgeKind.ClipEnd) edges.Add(e.Kind + " " + s.NameOf(NameKind.Clip, e.Id));
                    }
                }

                long fires = s.Bond.Stats.Fires;
                long untaken = s.Driver.UntakenOps;
                uint retreatPress = s.Frame;
                Assert.That(s.PressInput("HitButton", Beast), Is.True);
                yield return Until(() => { Listen(); return edges.Count > 0; }, 10f, "the timeline to start",
                    () => StartContext(s, beast, retreatPress, fires, untaken, sawInput));
                Assert.That(edges[0], Is.EqualTo("ClipStart Retreat"));
                yield return Until(() => { Listen(); return Z(pg) > 1f; }, 10f, "the beast to move");
                yield return Until(() => { Listen(); return edges.Count > 1; }, 10f, "the timeline to end");
                Assert.That(edges, Is.EqualTo(new[] { "ClipStart Retreat", "ClipEnd Retreat" }));
                Assert.That(Z(pg), Is.EqualTo(Away).Within(0.2f));

                s.Driver.Paused = true;
                EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
                LocalTransform there = em.GetComponentData<LocalTransform>(beast);
                uint now = s.Frame;
                Assert.That(s.RewindAndReplay(50), Is.True, s.Driver.Trace.Last().Text);
                Assert.That(s.Frame, Is.EqualTo(now));
                LocalTransform again = em.GetComponentData<LocalTransform>(beast);
                Assert.That((again.Position, again.Rotation), Is.EqualTo((there.Position, there.Rotation)), "the same bits after a rewind and replay: " + string.Join(" | ", s.Driver.Trace.Select(t => t.Frame + " " + t.Text)));

                Assert.That(s.GoBack(20), Is.True);
                yield return null;
                yield return null;
                Assert.That(Z(pg), Is.InRange(0.2f, Away - 0.2f), "20 frames earlier the beast was on its way");
                float paused = Z(pg);
                for (int i = 0; i < 10; i++) yield return null;
                Assert.That(Z(pg), Is.EqualTo(paused), "a paused world holds its timelines");

                s.Driver.Paused = false;
                yield return Until(() => Mathf.Abs(Z(pg) - Away) < 0.2f, 10f, "the replayed retreat");
                pg.Panel.Root.Q<DropdownField>("command-timeline").index = 1;
                pg.Target = Beast;
                pg.Panel.SayVerb("play_tl");
                Assert.That(pg.Panel.ResultText, Does.StartWith("Accepted"));
                yield return Until(() => Z(pg) < 0.1f, 10f, "Return to bring it home");

                using EntityQuery tick = em.CreateEntityQuery(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<TimelineKindTick>() }, Options = EntityQueryOptions.IncludeSystems });
                Assert.That(tick.GetSingleton<TimelineKindTick>().DroppedStarts, Is.Zero);

                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("another playground already runs in world"));
                GameObject copy = Object.Instantiate(pg.gameObject);
                yield return null;
                yield return null;
                var second = copy.GetComponent<BondSvLegoPlayground>();
                Assert.That((second.Session, second.enabled), Is.EqualTo(((BondSvLegoSession)null, false)), "one playground per world");
                Object.Destroy(copy);
                uint frame = s.Frame;
                yield return Until(() => s.Frame > frame + 2, 10f, "the first playground to run on");

                pg.ResetWorld();
                Assert.That(pg.Session, Is.Not.Null, "Reset starts again at once: the scene is already loaded");
                Assert.That(pg.Session.SceneClips.Count, Is.EqualTo(2));
            }
            finally
            {
                unloading = SceneManager.UnloadSceneAsync(scene);
            }
            while (unloading != null && !unloading.isDone) yield return null;
            yield return null;
            yield return null;
            Assert.That(World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<global::Tl.TlSimulationGroup>().RateManager, Is.Null, "tl runs on its own clock again");
        }
    }
}
#endif
