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

        const string SeedPath = "Assets/BondTimelineUnit/Bond Timeline Unit World.asset";
        const string OldSeed = "When HitButton is pressed, if Health is below 50% of MaxHealth, then play_tl Retreat.";
        const string NewSeed = "WHEN event LowHealth starts THEN play_tl Retreat";

        static string SeedSha256(byte[] bytes)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return System.BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static void RequireGeneratedDefault()
        {
            var source = UnityEditor.AssetDatabase.LoadAssetAtPath<BondSvLegoWorldSettings>(SeedPath);
            Assert.That(source, Is.Not.Null, "The tracked sample settings must be present");
            if (source.StarterRule == NewSeed) return;
            Assert.That(source.StarterRule, Is.EqualTo(OldSeed), "Never change a customized sample; use the clean tracked fixture");
            string project = System.IO.Directory.GetParent(Application.dataPath).FullName;
            string repo = System.IO.Directory.GetParent(System.IO.Directory.GetParent(project).FullName).FullName;
            string destination = System.Environment.GetEnvironmentVariable("BOND_REPORTS");
            Assert.That(string.IsNullOrEmpty(destination), Is.False, "Generate the tracked seed in the licensed isolated report fixture only");
            string reports = System.IO.Path.GetFullPath(System.IO.Path.Combine(repo, destination));
            string reportRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(repo, "artifacts", "bond-ci")) + System.IO.Path.DirectorySeparatorChar;
            var comparison = Application.platform == RuntimePlatform.WindowsEditor ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal;
            Assert.That(reports.StartsWith(reportRoot, comparison) && System.IO.Directory.Exists(reports), Is.True, "Reports must be the existing hosted run directory");
            string artifact = System.IO.Path.Combine(reports, "timeline-unit-lowhealth-seed.generated.asset");
            Assert.That(System.IO.File.Exists(artifact), Is.False, "Do not overwrite a previous generation receipt");
            string sourceFile = System.IO.Path.Combine(project, SeedPath);
            byte[] originalBytes = System.IO.File.ReadAllBytes(sourceFile);
            Assert.That(SeedSha256(originalBytes), Is.EqualTo("a9b80ca3c2347a2073a0b74e9de17c1c4b7adfae0a80f24870f87c570997a34f"), "Generate from the exact tracked old seed only");
            string originalState = JsonUtility.ToJson(source);
            string folderName = "__BondLowHealthSeed_" + System.Guid.NewGuid().ToString("N");
            string guid = UnityEditor.AssetDatabase.CreateFolder("Assets", folderName);
            string folder = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            Assert.That(folder, Is.EqualTo("Assets/" + folderName));
            string copyPath = folder + "/Bond Timeline Unit World.asset";
            byte[] generated = null;
            try
            {
                Assert.That(UnityEditor.AssetDatabase.CopyAsset(SeedPath, copyPath), Is.True);
                var copy = UnityEditor.AssetDatabase.LoadAssetAtPath<BondSvLegoWorldSettings>(copyPath);
                Assert.That(copy, Is.Not.Null);
                Assert.That(copy.name, Is.EqualTo(source.name));
                Assert.That(JsonUtility.ToJson(copy), Is.EqualTo(originalState), "The Editor copy retains all existing values");
                copy.StarterRule = NewSeed;
                string expected = JsonUtility.ToJson(copy);
                UnityEditor.EditorUtility.SetDirty(copy);
                UnityEditor.AssetDatabase.SaveAssetIfDirty(copy);
                UnityEditor.AssetDatabase.ImportAsset(copyPath, UnityEditor.ImportAssetOptions.ForceUpdate | UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                var restored = UnityEditor.AssetDatabase.LoadAssetAtPath<BondSvLegoWorldSettings>(copyPath);
                Assert.That(restored, Is.Not.Null);
                Assert.That(restored.StarterRule, Is.EqualTo(NewSeed));
                Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(expected), "The Editor serialized exactly the requested semantic change");
                generated = System.IO.File.ReadAllBytes(System.IO.Path.Combine(project, copyPath));
                Assert.That(generated, Is.Not.Empty);
            }
            finally
            {
                if (!UnityEditor.AssetDatabase.DeleteAsset(folder))
                    throw new System.InvalidOperationException("Could not clean temporary seed copy: " + folder);
            }
            Assert.That(System.IO.File.ReadAllBytes(sourceFile), Is.EqualTo(originalBytes), "Do not change the tracked source during generation");
            System.IO.File.WriteAllBytes(artifact, generated);
            System.IO.File.WriteAllText(artifact + ".receipt.txt", "source-sha256=" + SeedSha256(originalBytes) + "\ngenerated-sha256=" + SeedSha256(generated) + "\n");
            Assert.Fail("Tracked starter is old; Editor-generated candidate saved in hosted artifact. Commit only exact generated bytes and rerun the actual default regression.");
        }

        [UnityTest]
        public IEnumerator DefaultLowHealthRuleStartsRetreatFromSvAndReentersOnce()
        {
            RequireGeneratedDefault();
            Assert.That(System.IO.File.Exists(ScenePath), Is.True, "Build the tracked Timeline Unit sample in the disposable project");
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            UnityEngine.AsyncOperation unloading = null;
            try
            {
                var pg = scene.GetRootGameObjects().Select(g => g.GetComponent<BondSvLegoPlayground>()).Single(p => p != null);
                yield return Until(() => pg.Session != null, 90f, "the session to start");
                BondSvLegoSession s = pg.Session;
                CollectionAssert.AreEqual(new[] { "Retreat", "Return" }, s.SceneClips);
                Assert.That(s.TryGetSceneEntity(Beast, out _), Is.True);
                yield return Until(() => s.Frame > 2, 10f, "first frames");
                Assert.That(s.Settings.StarterRule, Is.EqualTo(NewSeed));
                Assert.That(pg.Panel.Root.Q<TextField>("rule").value, Is.EqualTo(NewSeed));
                Assert.That(s.Health(Beast), Is.EqualTo(100));
                Assert.That(s.MaxHealth(Beast), Is.EqualTo(100));
                Assert.That(s.Shield(Beast), Is.Zero);
                Assert.That(Z(pg), Is.EqualTo(0f).Within(0.1f));
                Assert.That(pg.Panel.ArmRule().Verdict, Is.EqualTo(Verdict.Accepted), pg.Panel.ResultText);
                Assert.That(pg.Panel.ExactText, Is.EqualTo(NewSeed));
                uint last = s.Frame, slot = (uint)s.Units[Beast].Slot;
                int enters = 0, leaves = 0, retreatStarts = 0, retreatEnds = 0, returnEnds = 0;
                void Listen()
                {
                    if (last == s.Frame) return;
                    Assert.That(s.Frame, Is.EqualTo(last + 1), "no frame was missed");
                    last = s.Frame;
                    foreach (Edge e in s.Driver.LastEdges)
                    {
                        if (e.Slot == slot && e.Id == (ushort)global::LegoPackSv.Event.LowHealth)
                        {
                            if (e.Kind == EdgeKind.EventEnter) enters++;
                            if (e.Kind == EdgeKind.EventLeave) leaves++;
                        }
                        if (e.Kind != EdgeKind.ClipStart && e.Kind != EdgeKind.ClipEnd) continue;
                        string name = s.NameOf(NameKind.Clip, e.Id);
                        if (name != "Retreat" && name != "Return") continue;
                        Assert.That(e.Slot, Is.EqualTo(slot));
                        if (name == "Retreat") { if (e.Kind == EdgeKind.ClipStart) retreatStarts++; else retreatEnds++; }
                        else if (e.Kind == EdgeKind.ClipEnd) returnEnds++;
                    }
                }
                IEnumerator Frames(uint n) { uint target = s.Frame + n; return Until(() => { Listen(); return s.Frame >= target; }, 10f, "frames to settle"); }
                void Say(string verb, int amount) => Assert.That(s.Say(verb, Beast, amount, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
                bool Low() => s.Level(Beast, global::LegoPackSv.Event.LowHealth);
                yield return Frames(3);
                long initialFires = s.Bond.Stats.Fires;
                Say("hit", 70); yield return Frames(3);
                Assert.That(s.Health(Beast), Is.EqualTo(30)); Assert.That(Low(), Is.False);
                Assert.That((enters, retreatStarts), Is.EqualTo((0, 0)));
                Assert.That(Z(pg), Is.EqualTo(0f).Within(0.1f));
                Say("hit", 1);
                yield return Until(() => { Listen(); return retreatStarts == 1; }, 10f, "SV entry to start Retreat");
                Assert.That(s.Health(Beast), Is.EqualTo(29)); Assert.That(Low(), Is.True); Assert.That(enters, Is.EqualTo(1));
                Say("hit", 9);
                yield return Until(() => { Listen(); return retreatEnds == 1; }, 10f, "Retreat to finish");
                yield return Frames(3);
                Assert.That(s.Health(Beast), Is.EqualTo(20)); Assert.That(Low(), Is.True);
                Assert.That((enters, retreatStarts), Is.EqualTo((1, 1)));
                Assert.That(s.Bond.Stats.Fires, Is.EqualTo(initialFires + 1)); Assert.That(Z(pg), Is.EqualTo(Away).Within(0.2f));
                Say("heal", 19); yield return Frames(3);
                Assert.That(s.Health(Beast), Is.EqualTo(39)); Assert.That(Low(), Is.True); Assert.That(leaves, Is.Zero);
                Say("heal", 1); yield return Frames(3);
                Assert.That(s.Health(Beast), Is.EqualTo(40)); Assert.That(Low(), Is.False); Assert.That(leaves, Is.EqualTo(1));
                pg.Panel.Root.Q<DropdownField>("command-timeline").index = 1; pg.Target = Beast; pg.Panel.SayVerb("play_tl");
                Assert.That(pg.Panel.ResultText, Does.StartWith("Accepted"));
                yield return Until(() => { Listen(); return returnEnds == 1; }, 10f, "Return to finish");
                Assert.That(Z(pg), Is.EqualTo(0f).Within(0.2f));
                Say("hit", 11);
                yield return Until(() => { Listen(); return retreatStarts == 2; }, 10f, "new entry to start Retreat again");
                Assert.That(s.Health(Beast), Is.EqualTo(29)); Assert.That(Low(), Is.True); Assert.That(enters, Is.EqualTo(2));
                yield return Until(() => { Listen(); return retreatEnds == 2; }, 10f, "second Retreat to finish");
                Assert.That(Z(pg), Is.EqualTo(Away).Within(0.2f)); Assert.That(s.Bond.Stats.Fires, Is.EqualTo(initialFires + 2));
                EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
                using EntityQuery tick = em.CreateEntityQuery(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<TimelineKindTick>() }, Options = EntityQueryOptions.IncludeSystems });
                Assert.That(tick.GetSingleton<TimelineKindTick>().DroppedStarts, Is.Zero);
            }
            finally { unloading = SceneManager.UnloadSceneAsync(scene); }
            while (unloading != null && !unloading.isDone) yield return null;
            yield return null; yield return null;
            Assert.That(World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<global::Tl.TlSimulationGroup>().RateManager, Is.Null);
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
