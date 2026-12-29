using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Bond;
using Bond.Unity.Timeline.Editor;
using NUnit.Framework;
using Tl;
using Tl.Generated;
using Tl.Unity;
using Tl.Unity.Editor;
using Unity.Collections;
using UnityEditor;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Bond.Unity.Timeline.Tests.EditMode
{
    public sealed unsafe class BondTimelineEditModeTests
    {
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _made.Count - 1; i >= 0; i--)
            {
                if (_made[i] != null)
                    UnityEngine.Object.DestroyImmediate(_made[i]);
            }
            _made.Clear();
        }

        private static byte[] BuildTestLibrary(int count, uint duration)
        {
            byte[] loopTlb = BondTlWorld.BuildMinimalTlb(duration, loop: true);
            byte[] channelTlb = BondTlWorld.BuildMinimalTlb(duration, loop: false);
            var parts = new LibraryPart[count];
            for (int i = 0; i < count; i++)
            {
                parts[i] = new LibraryPart
                {
                    Name = "Clip" + i.ToString("D3"),
                    Tlb = i == 0 ? loopTlb : channelTlb,
                };
            }
            return LibraryAssembler.Assemble(parts, 60u, LibrarySettings.Default);
        }

        private static BondOp TlOp(byte port, ushort tl, int amount = 0)
        {
            var op = default(BondOp);
            op.Kind = (OpKind)port;
            op.A = tl;
            op.Amount = amount;
            return op;
        }

        [Test]
        public void BondTlHostHandlesEveryVerbAndEmitsClipEdgesAndRewindsExactly()
        {
            byte[] lib = BuildTestLibrary(72, 40);
            using var tlWorld = new BondTlWorld(new[] { 1, 2 }, snapshotWindow: 64, customLibraryBytes: lib);
            var edges = new List<Edge>();

            var start1 = TlOp(BondPorts.TlStart, 1);
            var start66 = TlOp(BondPorts.TlStart, 66);
            var start70 = TlOp(BondPorts.TlStart, 70);
            tlWorld.Handle(ref start1, 1);
            tlWorld.Handle(ref start66, 1);
            tlWorld.Handle(ref start70, 2);

            tlWorld.CaptureSnapshot(0);
            tlWorld.Step(edges);
            CollectionAssert.Contains(edges, new Edge(EdgeKind.ClipStart, 1, 1));
            CollectionAssert.Contains(edges, new Edge(EdgeKind.ClipStart, 66, 1));
            CollectionAssert.Contains(edges, new Edge(EdgeKind.ClipStart, 70, 2));
            Assert.That(tlWorld.TickOf(1, 1), Is.EqualTo(1));
            Assert.That(tlWorld.TickOf(1, 66), Is.EqualTo(1));

            tlWorld.CaptureSnapshot(1);
            edges.Clear();
            var pause66 = TlOp(BondPorts.TlPause, 66);
            var speed70 = TlOp(BondPorts.TlSetSpeed, 70, 32);
            tlWorld.Handle(ref pause66, 1);
            tlWorld.Handle(ref speed70, 2);
            tlWorld.Step(edges);
            Assert.That(tlWorld.TickOf(1, 66), Is.EqualTo(1), "paused timeline holds tick");
            Assert.That(tlWorld.TickOf(2, 70), Is.EqualTo(3), "2x speed advances 2 ticks");

            var tickAtFrame2BeforeRewind = tlWorld.TickOf(2, 70);
            var summaryAtFrame4 = string.Empty;
            for (uint f = 2; f < 5; f++)
            {
                tlWorld.CaptureSnapshot(f);
                edges.Clear();
                if (f == 2)
                {
                    var resume66 = TlOp(BondPorts.TlResume, 66);
                    var seek70 = TlOp(BondPorts.TlSeek, 70, 20);
                    tlWorld.Handle(ref resume66, 1);
                    tlWorld.Handle(ref seek70, 2);
                }
                else if (f == 3)
                {
                    var rev70 = TlOp(BondPorts.TlReverse, 70, 1);
                    tlWorld.Handle(ref rev70, 2);
                }
                else if (f == 4)
                {
                    var stop66 = TlOp(BondPorts.TlStop, 66);
                    tlWorld.Handle(ref stop66, 1);
                }
                tlWorld.Step(edges);
            }
            summaryAtFrame4 = tlWorld.PlayingSummary(1) + "|" + tlWorld.PlayingSummary(2);
            CollectionAssert.Contains(edges, new Edge(EdgeKind.ClipEnd, 66, 1));

            Assert.That(tlWorld.RestoreSnapshot(2), Is.True);
            Assert.That(tlWorld.TickOf(2, 70), Is.EqualTo(tickAtFrame2BeforeRewind));

            for (uint f = 2; f < 5; f++)
            {
                edges.Clear();
                if (f == 2)
                {
                    var resume66 = TlOp(BondPorts.TlResume, 66);
                    var seek70 = TlOp(BondPorts.TlSeek, 70, 20);
                    tlWorld.Handle(ref resume66, 1);
                    tlWorld.Handle(ref seek70, 2);
                }
                else if (f == 3)
                {
                    var rev70 = TlOp(BondPorts.TlReverse, 70, 1);
                    tlWorld.Handle(ref rev70, 2);
                }
                else if (f == 4)
                {
                    var stop66 = TlOp(BondPorts.TlStop, 66);
                    tlWorld.Handle(ref stop66, 1);
                }
                tlWorld.Step(edges);
            }
            Assert.That(tlWorld.PlayingSummary(1) + "|" + tlWorld.PlayingSummary(2), Is.EqualTo(summaryAtFrame4));
            CollectionAssert.Contains(edges, new Edge(EdgeKind.ClipEnd, 66, 1));

            var reset1 = TlOp(BondPorts.TlReset, 0);
            tlWorld.Handle(ref reset1, 1);
            tlWorld.Step(edges);
            Assert.That(tlWorld.PlayingCount(1), Is.EqualTo(0));
        }

        [Test]
        public void BondTlWorldReadsTheRealTickOfARowThatStoresItAgainstAClock()
        {
            using var tlWorld = new BondTlWorld(new[] { 1 });
            var start = TlOp(BondPorts.TlStart, 2);
            tlWorld.Handle(ref start, 1);
            for (int i = 0; i < 5; i++)
                tlWorld.Step(null);
            Assert.That(tlWorld.TickOf(1, 2), Is.EqualTo(5));
            string summary = tlWorld.PlayingSummary(1);

            const ushort rowClock = 3;
            var manager = tlWorld.EcsWorld.EntityManager;
            var row = tlWorld.SlotToEntity[1];
            manager.AddComponentData(row, new TimelineClock { Value = rowClock });
            var stored = manager.GetBuffer<global::Tl.Unity.Playback>(row);
            TimelineTicks.Encode((global::Tl.Playback*)stored.GetUnsafePtr(), stored.Length, rowClock);

#pragma warning disable CS0618
            Assert.That(stored[0].Tick, Is.Not.EqualTo(5), "the row stores its tick against its clock");
#pragma warning restore CS0618
            Assert.That(tlWorld.TickOf(1, 2), Is.EqualTo(5));
            Assert.That(tlWorld.PlayingSummary(1), Is.EqualTo(summary));
        }

        [Test]
        public void ShowcaseBuilderKeepsAnExistingTimelineWithoutBondTracks()
        {
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/BondTimelinePreservationTest.playable");
            try
            {
                AssetDatabase.CreateAsset(timeline, path);
                timeline.CreateTrack<ActivationTrack>(null, "Designer Track");
                AssetDatabase.SaveAssets();

                var existing = BondShowcaseTimelineBuilder.CreateOrUpdate(path);
                Assert.That(existing, Is.EqualTo(timeline));
                Assert.That(existing.GetOutputTracks().Single().name, Is.EqualTo("Designer Track"));
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
                if (timeline != null) UnityEngine.Object.DestroyImmediate(timeline);
            }
        }

        [Test]
        public void IdenticalCuesFromTwoTimelineEntitiesHaveSeparateHistory()
        {
            using var world = new World("bond-tl-cue-sources");
            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            _made.Add(config);
            BondArenaRuntime* runtime = BondArenaRuntime.Create(config.ToUnmanagedParams());
            try
            {
                var em = world.EntityManager;
                Entity arena = em.CreateEntity(typeof(BondWorldState));
                em.SetComponentData(arena, new BondWorldState { Runtime = runtime });
                Entity first = em.CreateEntity(typeof(BondCueInbox));
                Entity second = em.CreateEntity(typeof(BondCueInbox));
                var system = world.CreateSystem<BondCueSystem>();
                var cue = new BondCommandClip { Verb = BondArenaIds.VerbHit, Who = Who.Me, Amount = 10 };
                BondCuePulse pulse = MakePulse(0);

                PutPulse(first, pulse);
                PutPulse(second, pulse);
                system.Update(world.Unmanaged);
                Assert.That(runtime->Loop.Input.WeightAt(0), Is.EqualTo(2));

                PutPulse(first, MakePulse(1));
                system.Update(world.Unmanaged);
                Assert.That(runtime->Loop.Input.WeightAt(0), Is.EqualTo(3));

                PutPulse(first, pulse);
                system.Update(world.Unmanaged);
                Assert.That(runtime->Loop.Input.WeightAt(0), Is.EqualTo(3));

                Step();
                PutPulse(first, pulse);
                system.Update(world.Unmanaged);
                Assert.That(runtime->Loop.Input.WeightAt(1), Is.EqualTo(1));
                Step();
                PutPulse(second, pulse);
                system.Update(world.Unmanaged);
                Assert.That(runtime->Loop.Input.WeightAt(2), Is.EqualTo(1));
                Step();

                pulse.Direction = -1;
                PutPulse(first, pulse);
                system.Update(world.Unmanaged);
                Assert.That(runtime->CurrentFrame, Is.EqualTo(1));

                BondCuePulse MakePulse(ushort track)
                {
                    var frame = new Frame<TlNoSettings<BondCommandClip>, BondCommandClip>(default, cue, 10, 5, 0, track, default);
                    return BondCommandTrack.Cue(new TlFrame<BondCommandClip>(in frame));
                }

                void PutPulse(Entity entity, BondCuePulse value)
                {
                    BondCueInbox inbox = default;
                    inbox.Add(in value);
                    em.SetComponentData(entity, inbox);
                }

                void Step()
                {
                    runtime->StepPreApply();
                    runtime->StepUnits();
                    runtime->StepPostObserve();
                }
            }
            finally
            {
                BondArenaRuntime.Destroy(runtime);
            }
        }

        [Test]
        public void ShowcaseClipBakedInCodeAdmitsAsIssuerTimelineAndRewindsWithoutDoubleSubmit()
        {
            ulong legacyHash = RunShowcaseCues(false, false);
            Assert.That(RunShowcaseCues(true, false), Is.EqualTo(legacyHash));
            Assert.That(RunShowcaseCues(true, true), Is.EqualTo(legacyHash));
        }

        ulong RunShowcaseCues(bool usePresetKey, bool reorderPresetRows)
        {
            TlGeneratedBootstrap.InstallAll();

            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.name = "BondCueTest";
            timeline.editorSettings.frameRate = 60.0;
            _made.Add(timeline);

            var track = timeline.CreateTrack<TlTrack>(null, "Bond Commands");
            track.Template = new Bond_Unity_Timeline_BondCommandClip_TlData();
            BondShowcaseTimelineBuilder.AddCommandClip(track, 0.05, 0.05, "Shield Hero", BondArenaIds.VerbShield, Who.Me, 80, 120);
            BondShowcaseTimelineBuilder.AddPresetClip(track, 0.15, 0.20, "Arm Reactive Thorns", presetIndex: 1);
            if (usePresetKey)
            {
                var clip = (TlClip)track.GetClips().Single(item => item.displayName == "Arm Reactive Thorns").asset;
                var data = (Bond_Unity_Timeline_BondCommandClip_TlData)clip.Data;
                data.Choice = new BondCueChoice { PresetKey = BondPresetLibrary.PresetKey("reactive_thorns") };
            }

            var go = new GameObject("BondCueDirector");
            _made.Add(go);
            var director = go.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = true;

            using var world = new World("bond-tl-cue-test");
            using var blobs = new BlobAssetStore(128);
            var hybrid = typeof(Baker<>).Assembly;
            var utility = hybrid.GetType("Unity.Entities.BakingUtility", true);
            var flags = Enum.Parse(utility.GetNestedType("BakingFlags", BindingFlags.Public | BindingFlags.NonPublic), "AssignName");
            var settings = Activator.CreateInstance(hybrid.GetType("Unity.Entities.BakingSettings", true), flags, blobs);
            utility.GetMethod("BakeGameObjects", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { world, new[] { go }, settings });

            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            var presets = BondPresetLibrary.CreateRuntimeDefault();
            _made.Add(config);
            _made.Add(presets);
            BondArenaRuntime* rt = BondArenaRuntime.Create(config.ToUnmanagedParams());

            var em = world.EntityManager;
            Entity wsEntity = em.CreateEntity(typeof(BondWorldState), typeof(BondStepRequest));
            em.SetComponentData(wsEntity, new BondWorldState
            {
                Runtime = rt,
                AutoStep = 1,
                LastProbeResult = BondBurstProbe.Unseen,
                LastFrame = 0,
                LastStateHash = rt->LastStateHash,
                OwnedBySystem = 1,
            });
            em.SetComponentData(wsEntity, new BondStepRequest());
            BondLockstepController.PopulatePresetBuffer(em, wsEntity, rt, presets);
            if (reorderPresetRows)
            {
                var rows = em.GetBuffer<BondPresetRow>(wsEntity);
                var thorns = rows[1];
                rows[1] = rows[0];
                rows[0] = thorns;
            }

            var tlLib = world.CreateSystem<TlLibrarySystem>();
            var tlReg = world.CreateSystem<TlTimelineRegisterSystem>();
            var tlAwake = world.CreateSystem<TlPlayOnAwakeSystem>();
            var tlTick = world.CreateSystem<TimelineKindTickSystem>();
            var jobsType = Type.GetType("Tl.Generated.TlAuto_Bond_Unity_Timeline_Jobs, Bond.Unity.Timeline", true);
            var tlJobs = world.CreateSystem(typeof(TlKindSystem<>).MakeGenericType(jobsType));
            var cueSys = world.CreateSystem<BondCueSystem>();
            var bondPre = world.CreateSystem<BondPreStepSystem>();
            var bondPost = world.CreateSystem<BondPostStepSystem>();

            void StepTimeline(bool forward)
            {
                tlLib.Update(world.Unmanaged);
                tlReg.Update(world.Unmanaged);
                tlAwake.Update(world.Unmanaged);
                using (var sq = em.CreateEntityQuery(ComponentType.ReadWrite<TimelineStep>()))
                {
                    if (!sq.IsEmptyIgnoreFilter)
                        sq.SetSingleton(new TimelineStep { Forward = forward });
                }

                tlTick.Update(world.Unmanaged);
                tlJobs.Update(world.Unmanaged);
                cueSys.Update(world.Unmanaged);
                em.CompleteAllTrackedJobs();
            }

            void StepArena()
            {
                bondPre.Update(world.Unmanaged);
                bondPost.Update(world.Unmanaged);
                em.CompleteAllTrackedJobs();
            }

            for (int i = 0; i < 15; i++)
            {
                StepTimeline(forward: true);
                StepArena();
            }

            Assert.That(rt->Units[0].Shield, Is.EqualTo(80), "timeline Shield Boost cue applied once");
            Assert.That(rt->Loop.Ledger.LiveCount, Is.EqualTo(2), "Shield grant + Reactive Thorns reactor grant");
            Assert.That(rt->Loop.Reactors.ArmedCount, Is.EqualTo(1), "Reactive Thorns rule armed by timeline cue");

            uint frameAt15 = rt->CurrentFrame;
            ulong hashAt15 = rt->LastStateHash;
            Assert.That(frameAt15, Is.EqualTo(15u));

            for (int i = 0; i < 12; i++)
                StepTimeline(forward: false);

            Assert.That(rt->CurrentFrame, Is.LessThanOrEqualTo(4u), "backward cue rewound arena back to first clip start frame");
            Assert.That(rt->Units[0].Shield, Is.EqualTo(0), "rewinding past clip 1 undid Shield");
            Assert.That(rt->Loop.Reactors.ArmedCount, Is.EqualTo(0), "rewinding past clip 2 disarmed rule");

            while (rt->CurrentFrame < frameAt15)
            {
                StepTimeline(forward: true);
                StepArena();
            }

            Assert.That(rt->Units[0].Shield, Is.EqualTo(80), "forward scrub after rewind must not double-apply Shield (still 80, not 160)");
            Assert.That(rt->Loop.Ledger.LiveCount, Is.EqualTo(2), "forward scrub after rewind must keep exact grant count without duplicate admit");
            Assert.That(rt->Loop.Reactors.ArmedCount, Is.EqualTo(1));
            Assert.That(rt->LastStateHash, Is.EqualTo(hashAt15), "StateHash matches original frame 15 after backward + forward scrub");
            return rt->LastStateHash;
        }

        [Test]
        public void BondCommandClipRegistersMenuStub()
        {
            var wanted = TlMenuStubFiles.Wanted();
            Assert.That(wanted.ContainsKey("Bond_Unity_Timeline_BondCommandClip_TlMenu.cs"), Is.True);
            StringAssert.Contains("Bond/Command", wanted["Bond_Unity_Timeline_BondCommandClip_TlMenu.cs"]);
        }
    }
}
