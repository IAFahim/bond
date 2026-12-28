using System;
using System.IO;
using System.Reflection;
using System.Text;
using Bond;
using Bond.Author;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Bond.Unity.Editor.BondPlaygroundBuilder;

namespace Bond.Unity.Tests.EditMode
{
    public sealed unsafe class BondEditModeTests
    {
        [Test]
        public void InvisibleMaxFramesCapsHowLongInvisibilityMayBeAskedFor()
        {
            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            VerbSpecSettings verbs = config.Verbs;
            verbs.InvisibleMaxFrames = 40;
            config.Verbs = verbs;
            BondArenaRuntime* runtime = BondArenaRuntime.Create(config.ToUnmanagedParams());
            try
            {
                AdmitResult Ask(int frames)
                {
                    var ctx = BondContext.Empty(runtime->CurrentFrame);
                    ctx.Speaker = 0;
                    var cmd = new BondCommand { Verb = BondArenaIds.VerbInvisible, Who = Who.Me, Presence = Has.Frames, Frames = frames };
                    return runtime->Loop.Admit(ref cmd, ref ctx, BondArenaIds.IssuerDev, 10000, runtime->CurrentFrame);
                }

                Assert.That(Ask(40).Verdict, Is.EqualTo(Verdict.Accepted));
                AdmitResult tooLong = Ask(41);
                Assert.That(tooLong.Verdict, Is.EqualTo(Verdict.Rejected));
                Assert.That(tooLong.Reason, Is.EqualTo(Reason.DurationOutOfRange));
            }
            finally
            {
                BondArenaRuntime.Destroy(runtime);
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void OverlappingInvisibilityGrantsEndOnlyWhenTheLastExpires()
        {
            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            BondArenaRuntime* runtime = BondArenaRuntime.Create(config.ToUnmanagedParams());
            try
            {
                Grant(10);
                StepTo(5);
                Grant(20);
                StepTo(11);
                Assert.That(runtime->Units[0].EventMask & BondArenaIds.EvBitInvisible, Is.Not.Zero);
                Assert.That(runtime->RewindTo(9), Is.True);
                StepTo(11);
                Assert.That(runtime->Units[0].EventMask & BondArenaIds.EvBitInvisible, Is.Not.Zero);
                StepTo(25);
                Assert.That(runtime->Units[0].EventMask & BondArenaIds.EvBitInvisible, Is.Not.Zero);
                StepTo(26);
                Assert.That(runtime->Units[0].EventMask & BondArenaIds.EvBitInvisible, Is.Zero);

                void Grant(int frames)
                {
                    uint now = runtime->CurrentFrame;
                    var ctx = BondContext.Empty(now);
                    ctx.Speaker = 0;
                    var cmd = new BondCommand { Verb = BondArenaIds.VerbInvisible, Who = Who.Me, Presence = Has.Frames, Frames = frames };
                    Assert.That(runtime->Loop.Admit(ref cmd, ref ctx, BondArenaIds.IssuerDev, 10000, now).Verdict, Is.EqualTo(Verdict.Accepted));
                }

                void StepTo(uint frame)
                {
                    while (runtime->CurrentFrame < frame)
                    {
                        runtime->StepPreApply();
                        runtime->StepUnits();
                        runtime->StepPostObserve();
                    }
                }
            }
            finally
            {
                BondArenaRuntime.Destroy(runtime);
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void BurstProbeRunsUnderBurstAndNeverFallsBackToManaged()
        {
            int managedProbe = BondBurstProbe.Unseen;
            BondBurstProbe.Mark(&managedProbe);
            Assert.That(managedProbe, Is.EqualTo(BondBurstProbe.Managed),
                "Sentinel must report Managed outside Burst, otherwise the Burst check would prove nothing.");

            var probeBuf = new NativeArray<int>(1, Allocator.TempJob);
            try
            {
                probeBuf[0] = BondBurstProbe.Unseen;
                var job = new BondBurstProbeJob { Probe = probeBuf };
                job.Schedule().Complete();
                Assert.That(probeBuf[0], Is.EqualTo(BondBurstProbe.Burst),
                    "BondBurstProbeJob ran as managed code instead of Burst-compiled native code.");
            }
            finally
            {
                probeBuf.Dispose();
            }
        }

        [Test]
        public void EcsSystemsRunUnderBurstWithZeroWarmAllocations()
        {
            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            BondArenaRuntime* rt = BondArenaRuntime.Create(config.ToUnmanagedParams());
            using var ecsWorld = new World("bond-ecs-zero-alloc-test");

            try
            {
                var simGroup = ecsWorld.GetOrCreateSystemManaged<SimulationSystemGroup>();
                var pre = ecsWorld.GetOrCreateSystem<BondPreStepSystem>();
                var post = ecsWorld.GetOrCreateSystem<BondPostStepSystem>();
                simGroup.AddSystemToUpdateList(pre);
                simGroup.AddSystemToUpdateList(post);
                simGroup.SortSystems();

                var em = ecsWorld.EntityManager;
                Entity singleton = em.CreateEntity(typeof(BondWorldState), typeof(BondStepRequest));
                em.SetComponentData(singleton, new BondWorldState
                {
                    Runtime = rt,
                    AutoStep = 1,
                    LastProbeResult = BondBurstProbe.Unseen,
                    LastFrame = 0,
                    LastStateHash = rt->LastStateHash,
                    LastStepNs = 0,
                    OwnedBySystem = 1
                });
                em.SetComponentData(singleton, new BondStepRequest());

                BondAuthorHelper.ArmRule(rt, "WHEN input Hit THEN Thorns 25 for 300 frames",
                    BondArenaIds.IssuerPlayer, 10000, out var analysis);
                Assert.That(analysis.Ok, Is.True);

                BondCommand hitCmd = new BondCommand
                {
                    Verb = BondArenaIds.VerbHit,
                    Who = Who.MyTarget,
                    Presence = Has.Amount,
                    Amount = 5
                };
                BondContext ctx = BondContext.Empty(0);
                ctx.Target = 0;
                rt->Loop.Admit(ref hitCmd, ref ctx, BondArenaIds.IssuerPlayer, 10000, 0);

                for (int i = 0; i < 120; i++)
                    simGroup.Update();

                var wsAfterWarmup = em.GetComponentData<BondWorldState>(singleton);
                Assert.That(wsAfterWarmup.LastProbeResult, Is.EqualTo(BondBurstProbe.Burst));
                Assert.That(wsAfterWarmup.LastFrame, Is.EqualTo(120u));

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 32; i++)
                    simGroup.Update();
                long allocDelta = GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.That(allocDelta, Is.Zero, $"Expected 0 B warm allocations across 32 ECS frames, got {allocDelta} B");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void Rewind60FramesAndReplayMatchesStateHashExactly()
        {
            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            BondArenaRuntime* rt = BondArenaRuntime.Create(config.ToUnmanagedParams());
            using var ecsWorld = new World("bond-rewind-parity-test");

            try
            {
                var simGroup = ecsWorld.GetOrCreateSystemManaged<SimulationSystemGroup>();
                simGroup.AddSystemToUpdateList(ecsWorld.GetOrCreateSystem<BondPreStepSystem>());
                simGroup.AddSystemToUpdateList(ecsWorld.GetOrCreateSystem<BondPostStepSystem>());
                simGroup.SortSystems();

                var em = ecsWorld.EntityManager;
                Entity e = em.CreateEntity(typeof(BondWorldState), typeof(BondStepRequest));
                em.SetComponentData(e, new BondWorldState { Runtime = rt, AutoStep = 1, OwnedBySystem = 1 });
                em.SetComponentData(e, new BondStepRequest());

                BondAuthorHelper.ArmRule(rt, "WHEN input Hit THEN Thorns 35 for 180 frames", BondArenaIds.IssuerPlayer, 10000, out _);

                ulong hashAt30 = 0;
                for (int f = 0; f < 60; f++)
                {
                    if (f == 10 || f == 35 || f == 45)
                    {
                        BondCommand c = new BondCommand { Verb = BondArenaIds.VerbHit, Who = Who.MyTarget, Presence = Has.Amount, Amount = 15 };
                        BondContext ctx = BondContext.Empty((uint)f);
                        ctx.Target = 0;
                        rt->Loop.Admit(ref c, ref ctx, BondArenaIds.IssuerPlayer, 10000, (uint)f);
                    }
                    if (f == 20)
                    {
                        BondCommand c = new BondCommand { Verb = BondArenaIds.VerbShield, Who = Who.Me, Presence = Has.Amount | Has.Frames, Amount = 50, Frames = 90 };
                        BondContext ctx = BondContext.Empty((uint)f);
                        ctx.Speaker = 0;
                        rt->Loop.Admit(ref c, ref ctx, BondArenaIds.IssuerPlayer, 10000, (uint)f);
                    }

                    simGroup.Update();
                    if (rt->CurrentFrame == 30u)
                        hashAt30 = rt->LastStateHash;
                }

                ulong hashAt60 = rt->LastStateHash;
                Assert.That(rt->CurrentFrame, Is.EqualTo(60u));
                Assert.That(hashAt30, Is.Not.Zero);
                Assert.That(hashAt60, Is.Not.Zero);

                int rewoundOk = 0;
                var rewindJob = new BondRewindJob { Runtime = rt, TargetFrame = 30u, Success = &rewoundOk };
                rewindJob.Schedule().Complete();

                Assert.That(rewoundOk, Is.EqualTo(1));
                Assert.That(rt->CurrentFrame, Is.EqualTo(30u));
                Assert.That(rt->LastStateHash, Is.EqualTo(hashAt30));

                for (int f = 0; f < 30; f++)
                    simGroup.Update();

                Assert.That(rt->CurrentFrame, Is.EqualTo(60u));
                Assert.That(rt->LastStateHash, Is.EqualTo(hashAt60), "Replaying 30 frames after rewind must yield identical StateHash.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void RuleTextRoundTripAndLoopDetectionMatchCoreAndAuthor()
        {
            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            BondArenaRuntime* rt = BondArenaRuntime.Create(config.ToUnmanagedParams());
            try
            {
                string ruleA = "WHEN input Hit IF Health < 50% of MaxHealth THEN Shield 80 for 60 frames";
                string ruleB = "WHEN input Hit IF Health < 2/4 of MaxHealth THEN Shield 80 for 60 frames";

                var a1 = BondAuthorHelper.AnalyzeRule(rt, ruleA);
                var a2 = BondAuthorHelper.AnalyzeRule(rt, ruleB);
                Assert.That(a1.Ok, Is.True, a1.LoopSummary);
                Assert.That(a2.Ok, Is.True, a2.LoopSummary);
                Assert.That(a1.CanFire, Is.True);
                Assert.That(a1.ScenarioCount, Is.GreaterThanOrEqualTo(3));

                ReactorDef def1 = a1.Definition;
                ReactorDef def2 = a2.Definition;
                Assert.That(RuleForm.Hash(ref def1), Is.EqualTo(RuleForm.Hash(ref def2)));

                byte[] buf = new byte[512];
                BondArenaRuleNames names = rt->GetRuleNames();
                TextResult w = RuleText.Write(ref def1, buf, ref names);
                Assert.That(w.Ok, Is.True);
                TextResult p = RuleText.Parse(buf.AsSpan(0, w.Position), ref names, out ReactorDef roundTripped);
                Assert.That(p.Ok, Is.True);
                Assert.That(RuleForm.Hash(ref roundTripped), Is.EqualTo(RuleForm.Hash(ref def1)));

                Assert.That(a1.Words, Is.EqualTo("When Hit is pressed, if Health is below 50% of MaxHealth, then Shield 80 for 60 frames."));
                var a3 = BondAuthorHelper.AnalyzeRule(rt, a1.Words);
                Assert.That(a3.Ok, Is.True, a3.LoopSummary);
                Assert.That(a3.CanonicalText, Is.EqualTo(a1.CanonicalText));

                var armRes = BondAuthorHelper.ArmRule(rt, "WHEN event Shielded starts THEN DamagePulse 25",
                    BondArenaIds.IssuerPlayer, 10000, out var firstArm);
                Assert.That(armRes.Verdict, Is.EqualTo(Verdict.Accepted));
                Assert.That(firstArm.HasLoop, Is.False);
                rt->StepPreApply();
                rt->StepUnits();
                rt->StepPostObserve();

                var loopAnalysis = BondAuthorHelper.AnalyzeRule(rt, "WHEN event LowHealth starts THEN Shield 40 for 30 frames");
                Assert.That(loopAnalysis.Ok, Is.True);
                Assert.That(loopAnalysis.HasLoop, Is.True, "Expected 2-rule loop LowHealth -> Shield -> Shielded -> DamagePulse -> LowHealth");
                Assert.That(loopAnalysis.LoopCount, Is.GreaterThanOrEqualTo(1));
            }
            finally
            {
                BondArenaRuntime.Destroy(rt);
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void BuildBatchAssetsExistAndAreValid()
        {
            var previous = SceneManager.GetActiveScene();
            var dirty = previous.isDirty;
            var roots = previous.GetRootGameObjects();
            int sceneCount = SceneManager.sceneCount;
            string guid = AssetDatabase.CreateFolder("Assets", "BondBuild_" + Guid.NewGuid().ToString("N"));
            Assert.That(guid, Is.Not.Empty);
            string folder = AssetDatabase.GUIDToAssetPath(guid);
            string InFolder(string path) => folder + "/" + Path.GetFileName(path);
            string path = InFolder(Builder.ScenePath);
            Scene OpenScratchScene()
            {
                var opened = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                Assert.That(opened.IsValid() && opened.isLoaded, Is.True);
                Assert.That(opened.path, Is.EqualTo(path));
                return opened;
            }

            Scene scene = default;
            try
            {
                var createSceneAsset = typeof(EditorSceneManager).GetMethod("CreateSceneAsset",
                    BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(string), typeof(bool) }, null);
                Assert.That(createSceneAsset, Is.Not.Null);
                Assert.That(createSceneAsset.Invoke(null, new object[] { path, false }), Is.True, path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                scene = OpenScratchScene();
                Assert.That(scene.rootCount, Is.Zero);
                Builder.BuildScene(path, scene);
                Assert.That(EditorSceneManager.CloseScene(scene, true), Is.True);
                scene = OpenScratchScene();
                var cfg = AssetDatabase.LoadAssetAtPath<BondPlaygroundConfig>(InFolder(Builder.ConfigPath));
                var presets = AssetDatabase.LoadAssetAtPath<BondPresetLibrary>(InFolder(Builder.PresetsPath));
                var timeline = AssetDatabase.LoadAssetAtPath<UnityEngine.Timeline.TimelineAsset>(InFolder(Builder.TimelinePath));
                Assert.That(cfg, Is.Not.Null);
                Assert.That(cfg.Settings.UnitCount, Is.EqualTo(ArenaSettings.Default().UnitCount));
                Assert.That(presets, Is.Not.Null);
                Assert.That(timeline, Is.Not.Null);
                if (Type.GetType("Bond.Unity.Timeline.Editor.BondShowcaseTimelineBuilder, Bond.Unity.Timeline.Editor") != null)
                    Assert.That(timeline.outputTrackCount, Is.GreaterThan(0));
                Assert.That(presets.Presets.Count, Is.EqualTo(6));
                Assert.That(presets.TryFindById("loop_trap_demo", out var loopPreset), Is.True);
                Assert.That(loopPreset.ConfidenceBp, Is.LessThan(10000));
                Assert.That(File.Exists(path), Is.True);

                var rig = Array.Find(scene.GetRootGameObjects(), root => root.TryGetComponent<BondLockstepController>(out _));
                Assert.That(rig, Is.Not.Null);
                var controller = rig.GetComponent<BondLockstepController>();
                Assert.That(controller.Config, Is.SameAs(cfg));
                Assert.That(controller.Presets, Is.SameAs(presets));
                Assert.That(controller.Director.playableAsset, Is.SameAs(timeline));
            }
            finally
            {
                if (SceneManager.GetActiveScene() != previous)
                    SceneManager.SetActiveScene(previous);
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                if (AssetDatabase.GUIDToAssetPath(guid) == folder)
                    Assert.That(AssetDatabase.DeleteAsset(folder), Is.True, folder);
            }

            Assert.That(AssetDatabase.IsValidFolder(folder), Is.False);
            Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCount));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(previous));
            Assert.That(previous.isDirty, Is.EqualTo(dirty));
            Assert.That(previous.GetRootGameObjects(), Is.EqualTo(roots));
        }
    }
}
