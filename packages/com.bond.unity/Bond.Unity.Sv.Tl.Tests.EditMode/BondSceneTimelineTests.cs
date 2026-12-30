using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Bond.Lego;
using Bond.Unity.Timeline;
using Bond.Unity.Sv.Tl.Editor;
using Bond.Unity.SvLego;
using Bond.Unity.SvLego.Editor;
using NUnit.Framework;
using Tl;
using Tl.Generated;
using Tl.Mathematics;
using Tl.Unity;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;
using Playback = Tl.Unity.Playback;

namespace Bond.Unity.Sv.Tl.Tests.EditMode
{
    public sealed unsafe class BondSceneTimelineTests
    {
        const int Beast = 2;
        const int RetreatTicks = 30;
        const float Far = 6f;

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

        BondSvLegoWorldSettings Settings(int stepsPerSecond = 20)
        {
            var settings = Made(ScriptableObject.CreateInstance<BondSvLegoWorldSettings>());
            settings.name = "Test World";
            settings.StepsPerSecond = stepsPerSecond;
            return settings;
        }

        TimelineAsset Move(string name, float to, int ticks = RetreatTicks)
        {
            var timeline = Made(ScriptableObject.CreateInstance<TimelineAsset>());
            timeline.name = name;
            BondTimelineUnitBuilder.FillMove(timeline, new float3(0f, 1f, 0f), new float3(0f, 1f, to), ticks / 60.0);
            return timeline;
        }

        GameObject Actor(string name, BondSvLegoWorldSettings settings, int unit, params TimelineAsset[] timelines)
        {
            GameObject go = Made(new GameObject(name));
            if (timelines.Length != 0)
            {
                var director = go.AddComponent<PlayableDirector>();
                director.playOnAwake = false;
                director.playableAsset = timelines[0];
                if (timelines.Length > 1) go.AddComponent<TlAlsoPlays>().Timelines.AddRange(timelines.Skip(1));
            }
            var bondUnit = go.AddComponent<BondUnitAuthoring>();
            bondUnit.WorldSettings = settings;
            bondUnit.Unit = unit;
            return go;
        }

        sealed class Stage : IDisposable
        {
            public readonly World World;
            readonly BlobAssetStore store = new BlobAssetStore(128);

            public Stage(params GameObject[] roots)
            {
                World = new World("BondSceneTimelines", WorldFlags.Game);
                Assembly hybrid = typeof(BakingSystem).Assembly;
                Type utility = hybrid.GetType("Unity.Entities.BakingUtility", true);
                Type flags = utility.GetNestedType("BakingFlags", BindingFlags.Public | BindingFlags.NonPublic);
                object settings = Activator.CreateInstance(hybrid.GetType("Unity.Entities.BakingSettings", true), Enum.Parse(flags, "AssignName"), store);
                utility.GetMethod("BakeGameObjects", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    .Invoke(null, new object[] { World, roots, settings });
                DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(World, DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default)
                    .Where(t => t == typeof(FixedStepSimulationSystemGroup) ||
                        t == typeof(BeginFixedStepSimulationEntityCommandBufferSystem) ||
                        t == typeof(EndFixedStepSimulationEntityCommandBufferSystem) ||
                        t.Assembly.GetName().Name.StartsWith("Tl.", StringComparison.Ordinal)).ToList());
            }

            public EntityManager Entities => World.EntityManager;

            public TlSimulationGroup Group => World.GetExistingSystemManaged<TlSimulationGroup>();

            public void Register() => World.GetExistingSystemManaged<InitializationSystemGroup>().Update();

            public void RunBondCueTracks()
            {
                Type jobs = Type.GetType("Tl.Generated.TlAuto_Bond_Unity_Timeline_Jobs, Bond.Unity.Timeline", true);
                Type kind = typeof(TlKindSystem<>).MakeGenericType(jobs);
                if (World.GetExistingSystem(kind) != SystemHandle.Null) return;
                Group.AddSystemToUpdateList(World.CreateSystem(kind));
                Group.SortSystems();
            }

            public void Dispose()
            {
                World.Dispose();
                store.Dispose();
            }
        }

        static Entity EntityOf(BondSvLegoSession s, int unit)
        {
            Assert.That(s.TryGetSceneEntity(unit, out Entity entity), Is.True, "unit " + unit + " has its object");
            return entity;
        }

        static float Z(Stage stage, Entity entity)
        {
            stage.Entities.CompleteAllTrackedJobs();
            return stage.Entities.GetComponentData<LocalTransform>(entity).Position.z;
        }

        static int Playing(Stage stage, Entity entity)
        {
            stage.Entities.CompleteAllTrackedJobs();
            int count = 0;
            foreach (Playback p in stage.Entities.GetBuffer<Playback>(entity, true))
                if (p.Timeline != 0 && (p.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0) count++;
            return count;
        }

        static List<string> ClipEdges(BondSvLegoSession s)
        {
            var edges = new List<string>();
            foreach (Edge e in s.Driver.LastEdges)
                if (e.Kind == EdgeKind.ClipStart || e.Kind == EdgeKind.ClipEnd) edges.Add(e.Kind + " " + s.NameOf(NameKind.Clip, e.Id) + " " + s.UnitNameOfSlot(e.Slot));
            return edges;
        }

        static string Bits(Stage stage, BondSvLegoSession s, Entity entity)
        {
            stage.Entities.CompleteAllTrackedJobs();
            LocalTransform t = stage.Entities.GetComponentData<LocalTransform>(entity);
            string place = BitConverter.SingleToInt32Bits(t.Position.x) + ":" + BitConverter.SingleToInt32Bits(t.Position.y) + ":" + BitConverter.SingleToInt32Bits(t.Position.z);
            int room = stage.Entities.GetBuffer<Playback>(entity, true).Length;
            var playbacks = stackalloc global::Tl.Playback[room];
            int count = TimelineTicks.Read(stage.Entities, entity, playbacks, room);
            var playing = new StringBuilder();
            for (int i = 0; i < count; i++)
                playing.Append(i == 0 ? "" : "|").Append(playbacks[i].Timeline).Append('@').Append(playbacks[i].Tick).Append('/').Append((int)playbacks[i].Flags);
            return s.Frame + " " + place + " " + playing + " " + string.Join(",", ClipEdges(s)) + " " + s.World.Digest();
        }

        static void Arm(BondSvLegoSession s, string rule)
        {
            AdmitResult armed = s.ArmRule(rule);
            Assert.That(armed.Verdict, Is.EqualTo(Verdict.Accepted), s.CheckRule(rule).Summary);
        }

        [Test]
        public void ARulePlaysTheScenesTimelineByNameAndHearsItStartAndEnd()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far), Move("Come Back", 0f)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            CollectionAssert.AreEqual(new[] { "Come Back", "Retreat" }, s.SceneClips);

            Arm(s, "WHEN input HitButton IF Health < 150% of MaxHealth THEN play_tl Retreat");
            Arm(s, "When the Retreat clip ends, then boost_power 80 for 60 frames.");
            s.Step();
            Assert.That(Z(stage, beast), Is.EqualTo(0f));
            int grants = LiveGrants(s);
            int power = s.Power(Beast);

            s.PressInput("HitButton", Beast);
            int started = -1, ended = -1;
            var all = new List<string>();
            for (int i = 0; i < 20; i++)
            {
                s.Step();
                List<string> edges = ClipEdges(s);
                all.AddRange(edges);
                if (edges.Any(e => e.StartsWith("ClipStart"))) started = i;
                if (edges.Any(e => e.StartsWith("ClipEnd"))) ended = i;
                if (started >= 0 && ended < 0 && i == started + 4) Assert.That(Z(stage, beast), Is.InRange(0.5f, Far - 0.1f), "halfway there");
                if (started >= 0 && ended < 0) Assert.That(LiveGrants(s), Is.EqualTo(grants), "play_tl leaves nothing to take back: its timeline ends by itself");
            }
            CollectionAssert.AreEqual(new[] { "ClipStart Retreat " + s.Units[Beast].Name, "ClipEnd Retreat " + s.Units[Beast].Name }, all);
            Assert.That(ended - started, Is.EqualTo(RetreatTicks / 3), "30 ticks at 60 per second are 10 frames at 20 per second");
            Assert.That(Z(stage, beast), Is.EqualTo(Far).Within(0.3f));
            Assert.That(Playing(stage, beast), Is.Zero);
            Assert.That(s.Power(Beast), Is.EqualTo(power + 80), "the rule on the clip's end fired");
            using EntityQuery tick = stage.Entities.CreateEntityQuery(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<TimelineKindTick>() }, Options = EntityQueryOptions.IncludeSystems });
            Assert.That(tick.GetSingleton<TimelineKindTick>().DroppedStarts, Is.Zero);
        }

        [Test]
        public void AmbiguousMotionNameIsRefusedButTheSelectedTimelineStillPlays()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("motion_1", Far), Move("Retreat", 1f)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            int timelineId = BondSceneClips.FirstId + s.SceneClips.ToList().IndexOf("motion_1");
            Assert.That(s.SceneClips, Does.Contain("motion_1"));
            string[] ambiguous =
            {
                "WHEN clip motion_1 starts THEN boost_power 20 for 60 frames",
                "When the motion_1 clip ends, then boost_power 20 for 60 frames.",
                "WHEN input HitButton THEN play_tl motion_1",
            };
            foreach (string rule in ambiguous)
            {
                var check = s.CheckRule(rule);
                Assert.That(check.Ok, Is.False, rule);
                Assert.That(check.Summary, Does.Contain("Ambiguous clip name 'motion_1'").And.Contain("Rename the timeline"), rule);
                Assert.That(s.ArmRule(rule).Verdict, Is.EqualTo(Verdict.Rejected), rule);
            }
            var unknown = s.CheckRule("WHEN input HitButton THEN play_tl NoSuchTimeline");
            Assert.That(unknown.Ok, Is.False);
            Assert.That(unknown.Summary, Does.Not.Contain("Ambiguous"));
            Assert.That(s.CheckRule("WHEN input HitButton THEN play_tl Retreat").Ok, Is.True);
            Assert.That(s.CheckRule("WHEN\tinput HitButton THEN play_tl Retreat").Ok, Is.True);
            Assert.That(s.CheckRule("WHEN\tHitButton is pressed, then boost_power 20 for 60 frames.").Ok, Is.True);
            const string unknownExact = "WHEN\tclip NoSuchTimeline starts THEN boost_power 20 for 60 frames";
            var names = s.Names;
            var originalDiagnostic = BondSvRules.Check(s.Bond, ref s.Tables.Tables, ref names, unknownExact);
            var unknownWithTab = s.CheckRule(unknownExact);
            Assert.That(unknownWithTab.Error, Is.EqualTo(originalDiagnostic.Error));
            Assert.That(unknownWithTab.ErrorPosition, Is.EqualTo(originalDiagnostic.ErrorPosition));
            Assert.That(unknownWithTab.Summary, Is.EqualTo(originalDiagnostic.Summary));
            string numeric = "WHEN input HitButton THEN play_tl " + timelineId;
            var selected = s.CheckRule(numeric);
            Assert.That(selected.Ok, Is.True, selected.Summary);
            Assert.That(selected.Exact, Is.EqualTo(numeric));

            s.Step();
            Assert.That(s.Say("play_tl", Beast, timelineId, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 20; i++) s.Step();
            Assert.That(Z(stage, beast), Is.EqualTo(Far).Within(0.3f));
        }

        [TestCase("clip-start", "\t", "clip motion_1 starts THEN boost_power 20 for 60 frames")]
        [TestCase("clip-end", "\r\n", "clip \"motion_1\" ends THEN boost_power 20 for 60 frames")]
        [TestCase("input", "\t", "input HitButton THEN play_tl motion_1")]
        [TestCase("event", "\n", "event Stunned starts THEN play_tl motion_1")]
        [TestCase("area", "\r", "area FireZone entered THEN play_tl motion_1")]
        [TestCase("value", "\f", "value Health drops THEN play_tl motion_1")]
        [TestCase("touch", "\v", "touch Ground starts THEN play_tl motion_1")]
        [TestCase("trigger", "\t", "trigger Pad entered THEN play_tl motion_1")]
        public void ExactWhitespaceRetainsAmbiguousClipDiagnostic(string arm, string separator, string clause)
        {
            TestContext.WriteLine("BOND139_WHITESPACE " + arm);
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("motion_1", Far), Move("Retreat", 1f)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Assert.That(s.SceneClips, Does.Contain("motion_1"));
            string rule = "WHEN" + separator + clause;
            var names = s.Names;
            TextResult exact = RuleText.Parse(Encoding.UTF8.GetBytes(rule), ref names, out _);
            Assert.That(exact.Error, Is.EqualTo(TextError.UnknownName), "Exact parser reached the colliding lookup");

            var check = s.CheckRule(rule);
            Assert.That(check.Ok, Is.False);
            Assert.That(check.Error, Is.EqualTo(TextError.UnknownName), "Ambiguous exact rule diagnostic");
            Assert.That(check.ErrorPosition, Is.EqualTo(exact.Position));
            Assert.That(check.Summary, Does.Contain("Ambiguous clip name 'motion_1'").And.Contain("Rename the timeline"));
            Assert.That(s.ArmRule(rule).Verdict, Is.EqualTo(Verdict.Rejected));
        }

        TimelineAsset Cheer(string verbName, int amount, int frames)
        {
            Assert.That(default(GeneratedRuleNames).Find(NameKind.Verb, Encoding.UTF8.GetBytes(verbName), out uint verb), Is.True, verbName);
            TlGeneratedBootstrap.InstallAll();
            TimelineAsset timeline = Move("Cheer", 1f, 12);
            var track = timeline.CreateTrack<TlTrack>(null, "Bond Commands");
            track.Template = new Bond_Unity_Timeline_BondCommandClip_TlData();
            TimelineClip clip = track.CreateClip<TlClip>();
            clip.start = 0;
            clip.duration = 0.1;
            var cue = (Bond_Unity_Timeline_BondCommandClip_TlData)((TlClip)clip.asset).Data;
            cue.Action = BondCueAction.PackCommand;
            cue.Verb = (ushort)verb;
            cue.Who = Who.Me;
            cue.Amount = amount;
            cue.Frames = frames;
            return timeline;
        }

        static int TimelineCues(BondSvLegoSession s) => s.Driver.Trace.Count(line => line.Text.StartsWith("timeline on ", StringComparison.Ordinal));

        [Test]
        public void APackCommandClipSpeaksForItsUnitOnceAndAReplayRepeatsIt()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Cheer("boost_power", 80, 60)));
            stage.RunBondCueTracks();
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Arm(s, "WHEN input HitButton THEN play_tl Cheer");
            s.Step();
            int power = s.Power(Beast);
            s.PressInput("HitButton", Beast);
            var first = new Dictionary<uint, string>();
            while (s.Frame < 12)
            {
                s.Step();
                first[s.Frame] = s.Power(Beast) + " " + s.World.Digest();
            }
            Assert.That(s.Power(Beast), Is.EqualTo(power + 80), "the clip's boost_power went to the unit whose timeline it is");
            Assert.That(TimelineCues(s), Is.EqualTo(1), s.Driver.Trace.Last().Text);
            StringAssert.Contains("timeline on " + s.Units[Beast].Name + " says boost_power 80 for 60 frames -> Accepted", s.Driver.Trace.First(line => line.Text.StartsWith("timeline on ", StringComparison.Ordinal)).Text);

            Assert.That(s.GoBack(9), Is.True, s.Driver.Trace.Last().Text);
            while (s.Frame < 12)
            {
                s.Step();
                Assert.That(s.Power(Beast) + " " + s.World.Digest(), Is.EqualTo(first[s.Frame]), "frame " + s.Frame + " after going back");
            }
            Assert.That(s.RewindAndReplay(9), Is.True);
            Assert.That(s.Power(Beast) + " " + s.World.Digest(), Is.EqualTo(first[12]));
            Assert.That(TimelineCues(s), Is.EqualTo(1), "the replays heard the clip again and said nothing twice");
        }

        [Test]
        public void AnArenaCommandClipInTheLegoSceneSaysWhatToChange()
        {
            BondSvLegoWorldSettings settings = Settings();
            TimelineAsset timeline = Cheer("heal", 5, 0);
            foreach (TrackAsset track in timeline.GetOutputTracks())
                foreach (TimelineClip clip in track.GetClips())
                    if (((TlClip)clip.asset).Data is Bond_Unity_Timeline_BondCommandClip_TlData cue) cue.Action = BondCueAction.Command;
            using var stage = new Stage(Actor("Beast", settings, Beast, timeline));
            stage.RunBondCueTracks();
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 6; i++) s.Step();
            Assert.That(TimelineCues(s), Is.Zero);
            Assert.That(s.Driver.Trace.Count(line => line.Text.Contains("Set its Action to Pack Command")), Is.EqualTo(1));
        }

        static int LiveGrants(BondSvLegoSession s)
        {
            int count = 0;
            for (int e = s.Bond.Ledger.NextLive(0); e >= 0; e = s.Bond.Ledger.NextLive(e + 1)) count++;
            return count;
        }

        [TestCase(20)]
        [TestCase(50)]
        [TestCase(60)]
        [TestCase(120)]
        public void RewindAndReplayGiveTheSameBits(int stepsPerSecond)
        {
            BondSvLegoWorldSettings settings = Settings(stepsPerSecond);
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far), Move("Wander", -Far, 45)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            Arm(s, "WHEN input HitButton THEN play_tl Retreat");
            Arm(s, "WHEN clip Retreat ends THEN play_tl Wander");
            var first = new Dictionary<uint, string>();
            void Run(Dictionary<uint, string> seen, uint until, bool fixedStepsBetween, bool press)
            {
                while (s.Frame < until)
                {
                    if (press && s.Frame == 12) s.PressInput("HitButton", Beast);
                    s.Step();
                    seen[s.Frame] = Bits(stage, s, beast);
                    for (int i = 0; fixedStepsBetween && i < 1 + s.Frame % 3; i++) stage.Group.Update();
                }
            }

            uint end = (uint)(12 + stepsPerSecond * 2);
            Run(first, end, true, true);
            Assert.That(first.Values.Count(v => v.Contains("ClipStart")), Is.EqualTo(2));
            Assert.That(first.Values.Count(v => v.Contains("ClipEnd")), Is.EqualTo(2));
            foreach (int back in new[] { 1, 7, stepsPerSecond, stepsPerSecond + stepsPerSecond / 2 })
            {
                if (back > settings.HistoryFrames) continue;
                Assert.That(s.GoBack(back), Is.True, s.Driver.Trace.Last().Text);
                Assert.That(s.Frame, Is.EqualTo(end - back));
                var again = new Dictionary<uint, string>();
                Run(again, end, false, false);
                foreach (KeyValuePair<uint, string> frame in again) Assert.That(frame.Value, Is.EqualTo(first[frame.Key]), "frame " + frame.Key + " after going back " + back);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AReplayFromBeforeTheStartPlaysItAgain(bool armLate)
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 90)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            var first = new Dictionary<uint, string>();
            void Run(Dictionary<uint, string> seen, uint until)
            {
                while (s.Frame < until)
                {
                    s.Step();
                    seen[s.Frame] = Bits(stage, s, beast);
                }
            }

            if (armLate) Run(first, 6);
            Arm(s, "When HitButton is pressed, if Health is below 50% of MaxHealth, then play_tl Retreat.");
            Run(first, 10);
            s.PressInput("HitButton", Beast);
            Run(first, 14);
            s.Say("hit", Beast, s.Health(Beast) * 3 / 4, 0, BondSvLegoSession.Designer, 10000);
            Run(first, 16);
            s.PressInput("HitButton", Beast);
            Run(first, 55);
            Assert.That(Z(stage, beast), Is.GreaterThan(Far - 0.3f));
            foreach (int back in new[] { 25, 42, 50 })
            {
                var again = new Dictionary<uint, string>();
                Assert.That(s.GoBack(back), Is.True, s.Driver.Trace.Last().Text);
                Run(again, 55);
                foreach (KeyValuePair<uint, string> frame in again) Assert.That(frame.Value, Is.EqualTo(first[frame.Key]), "frame " + frame.Key + " after going back " + back);
            }
            Assert.That(s.RewindAndReplay(50), Is.True);
            Assert.That(Bits(stage, s, beast), Is.EqualTo(first[55]));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(5)]
        public void ARewindAndReplayShowsTheSameTickAsBefore(int ticksAfterTheLastFrame)
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 120)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 12; i++) s.Step();
            for (int i = 0; i < ticksAfterTheLastFrame; i++) stage.Group.Update();
            string shown = Bits(stage, s, beast);
            Assert.That(s.RewindAndReplay(1), Is.True);
            Assert.That(Bits(stage, s, beast), Is.EqualTo(shown));
            Assert.That(s.RewindAndReplay(9), Is.True);
            Assert.That(Bits(stage, s, beast), Is.EqualTo(shown));

            Assert.That(s.GoBack(5), Is.True);
            s.Step();
            shown = Bits(stage, s, beast);
            Assert.That(s.Driver.RewindAndReplay(s.Frame, s.Frame, out _), Is.True);
            Assert.That(Bits(stage, s, beast), Is.EqualTo(shown), "a replay of nothing moves nothing");
        }

        [Test]
        public void AReplayInsideAReplayKeepsTheOutersTick()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 600)));
            stage.Register();
            using var timelines = BondTlStage.Create(stage.World, new[] { 0, 1, 2 }, 64, 20, null);
            void Run(uint from, uint until)
            {
                for (uint frame = from; frame < until; frame++)
                {
                    timelines.Capture(frame);
                    timelines.Step(frame, null);
                }
            }

            Run(0, 40);
            timelines.Clock.RunTo(ulong.MaxValue);
            Assert.That(timelines.Clock.Tick, Is.EqualTo(120ul));
            timelines.BeginReplay();
            Assert.That(timelines.PrepareRestore(24), Is.True);
            Run(24, 32);
            timelines.BeginReplay();
            Assert.That(timelines.PrepareRestore(24), Is.True);
            Run(24, 32);
            timelines.EndReplay();
            Run(32, 40);
            timelines.EndReplay();
            Assert.That(timelines.Clock.Tick, Is.EqualTo(120ul));
        }

        sealed class RefusingBridge : IBondHostBridge
        {
            public bool Refuse, ThrowOnEnd;
            public string Name => "refusing test";
            public void Handle(ref BondOp op, uint target) { }
            public void CaptureSnapshot(uint frame) { }
            public void Step(uint frame, float deltaTime, List<Edge> edges) { }
            public bool CanRestore(uint frame) => true;
            public bool PrepareRestore(uint frame) => !Refuse;
            public void EndReplay()
            {
                if (ThrowOnEnd) throw new InvalidOperationException(nameof(EndReplay));
            }
            public bool RestoreSnapshot(uint frame) => true;
            public void Dispose() { }
        }

        [Test]
        public void ALaterBridgeThrowingAtReplayEndStillLetsTheClockReachTheShownTick()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 120)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            var last = new RefusingBridge { ThrowOnEnd = true };
            s.Driver.AddBridge(last);
            Entity beast = EntityOf(s, Beast);
            s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 12; i++) s.Step();
            stage.Group.Update();
            stage.Group.Update();
            string shown = Bits(stage, s, beast);
            var failure = Assert.Throws<InvalidOperationException>(() => s.RewindAndReplay(9));
            Assert.That(failure.Message, Is.EqualTo(nameof(RefusingBridge.EndReplay)));
            Assert.That(Bits(stage, s, beast), Is.EqualTo(shown));
            last.ThrowOnEnd = false;
            Assert.That(s.RewindAndReplay(9), Is.True);
            Assert.That(Bits(stage, s, beast), Is.EqualTo(shown));
        }

        [Test]
        public void ARefusedRewindMovesNothing()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 120)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            var last = new RefusingBridge { Refuse = true };
            s.Driver.AddBridge(last);
            Entity beast = EntityOf(s, Beast);
            s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 12; i++) s.Step();
            string shown = Bits(stage, s, beast);
            foreach (int back in new[] { 1, 4, 11 })
            {
                Assert.That(s.GoBack(back), Is.False);
                Assert.That(Bits(stage, s, beast), Is.EqualTo(shown), "after a refused rewind of " + back);
            }
            float before = Z(stage, beast);
            stage.Group.Update();
            Assert.That(Z(stage, beast), Is.GreaterThan(before), "the ticks that were still owed come as if nobody asked");
            last.Refuse = false;
            Assert.That(s.GoBack(4), Is.True, s.Driver.RefusedBy);
            Assert.That(Z(stage, beast), Is.LessThan(before));
        }

        [Test]
        public void TheOldestFrameOfTheWindowCanStillBeRestored()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 600)));
            stage.Register();
            using var timelines = BondTlStage.Create(stage.World, new[] { 0, 1, 2 }, 8, 60, null);
            for (uint frame = 0; frame < 20; frame++)
            {
                timelines.Capture(frame);
                timelines.Step(frame, null);
            }
            Assert.That((timelines.CanRestore(11), timelines.CanRestore(12)), Is.EqualTo((false, true)));
            Assert.That(timelines.PrepareRestore(12), Is.True);
            Assert.That(timelines.Clock.Tick, Is.EqualTo(12ul));
            timelines.CancelRestore();
            Assert.That(timelines.Clock.Tick, Is.EqualTo(20ul));
            for (uint frame = 12; frame < 20; frame++) Assert.That(timelines.CanRestore(frame), Is.True, "a cancelled rewind keeps frame " + frame);
        }

        [Test]
        public void ARestartRightAfterTheEndIsHeardAsEndThenStart()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 11)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Arm(s, "WHEN clip Retreat starts THEN boost_power 20 HELD");
            int power = s.Power(Beast);
            var heard = new List<string>();
            void Frame()
            {
                s.Step();
                for (int i = 0; i < 3; i++) stage.Group.Update();
                List<string> edges = ClipEdges(s);
                Assert.That(edges.Count, Is.LessThan(2), "one frame never holds an end and the start after it: " + string.Join(",", edges));
                heard.AddRange(edges.Select(e => e.Split(' ')[0]));
            }
            void Play() => s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);

            Play();
            for (int i = 0; i < 10 && heard.Count == 0; i++) Frame();
            for (int i = 0; i < 20 && Playing(stage, EntityOf(s, Beast)) != 0; i++) Frame();
            Assert.That(Playing(stage, EntityOf(s, Beast)), Is.Zero, "the first run is over");
            Play();
            for (int i = 0; i < 3; i++) Frame();
            CollectionAssert.AreEqual(new[] { "ClipStart", "ClipEnd", "ClipStart" }, heard);
            Assert.That(Playing(stage, EntityOf(s, Beast)), Is.EqualTo(1));
            Assert.That(s.Power(Beast), Is.EqualTo(power + 20), "the boost of the second run holds");
            for (int i = 0; i < 6; i++) Frame();
            CollectionAssert.AreEqual(new[] { "ClipStart", "ClipEnd", "ClipStart", "ClipEnd" }, heard);
            Assert.That(s.Power(Beast), Is.EqualTo(power));
        }

        [Test]
        public void ATimelineWhoseObjectIsGoneEndsAgainInTheReplay()
        {
            BondSvLegoWorldSettings settings = Settings(60);
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 300)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 10; i++) s.Step();
            stage.Entities.CompleteAllTrackedJobs();
            stage.Entities.DestroyEntity(EntityOf(s, Beast));
            s.Step();
            CollectionAssert.AreEqual(new[] { "ClipEnd Retreat " + s.Units[Beast].Name }, ClipEdges(s));
            ulong bond = s.Bond.StateHash();
            Assert.That(s.GoBack(1), Is.True, s.Driver.RefusedBy);
            s.Step();
            CollectionAssert.AreEqual(new[] { "ClipEnd Retreat " + s.Units[Beast].Name }, ClipEdges(s));
            Assert.That(s.Bond.StateHash(), Is.EqualTo(bond));
            Assert.That(s.GoBack(5), Is.False);
            Assert.That(s.Driver.RefusedBy, Does.Contain("was loaded or removed after that frame"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RewindRestoresBoundVisibilityAndLeavesTheObserverAlone(bool hidden)
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            EntityManager manager = stage.Entities;
            using EntityQuery units = manager.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>());
            Entity beast = units.GetSingletonEntity();
            Entity observer = manager.Instantiate(beast);
            manager.RemoveComponent<BondUnit>(observer);
            using var timelines = BondTlStage.Create(stage.World, new[] { 0, 1, 2 }, 8, 20, null);
            Assert.IsTrue(timelines.TryGetEntity(Beast, out Entity primary));
            Assert.AreEqual(beast, primary);
            if (hidden) manager.AddComponent<Disabled>(beast);
            manager.SetComponentData(beast, LocalTransform.FromPosition(0f, 0f, 3f));
            timelines.Capture(1);
            if (hidden) manager.RemoveComponent<Disabled>(beast);
            else manager.AddComponent<Disabled>(beast);
            manager.SetComponentData(beast, LocalTransform.FromPosition(0f, 0f, 7f));
            manager.AddComponent<Disabled>(observer);
            manager.SetComponentData(observer, LocalTransform.FromPosition(0f, 0f, 9f));
            timelines.Capture(2);

            void Check(bool disabled, float position)
            {
                Assert.That(manager.HasComponent<Disabled>(beast), Is.EqualTo(disabled));
                Assert.That(Z(stage, beast), Is.EqualTo(position));
                Assert.That(manager.HasComponent<Disabled>(observer), Is.True);
                Assert.That(Z(stage, observer), Is.EqualTo(9f));
            }

            Assert.That(timelines.PrepareRestore(1), Is.True);
            Check(hidden, 3f);
            timelines.CancelRestore();
            Check(!hidden, 7f);
            Assert.That(timelines.Restore(1), Is.True);
            Check(hidden, 3f);
            Assert.That(timelines.Restore(2), Is.True);
            Check(!hidden, 7f);
            timelines.Dispose();
            Check(false, 0f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChangingThePrincipalBeforeCancelLeavesTheNewOwnersPoseAndQueueUntouched(bool remove)
        {
            var settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            var manager = stage.Entities;
            using var units = manager.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>());
            var actor = units.GetSingletonEntity();
            using var timelines = BondTlStage.Create(stage.World, new[] { 0, 1, 2 }, 8, 20, null);
            timelines.Capture(1);
            timelines.Capture(2);
            Assert.That(timelines.PrepareRestore(1), Is.True);
            if (remove) manager.RemoveComponent<BondUnit>(actor);
            else manager.SetComponentData(actor, new BondUnit { Index = Beast + 1 });
            manager.SetComponentData(actor, LocalTransform.FromPosition(0f, 0f, 27f));
            manager.AddComponent<Disabled>(actor);
            var queue = manager.GetBuffer<TimelineRequest>(actor);
            queue.Add(TimelineRequest.StopAll(-1));
            int requested = queue.Length;

            void Check()
            {
                Assert.That(Z(stage, actor), Is.EqualTo(27f));
                Assert.That(manager.HasComponent<Disabled>(actor), Is.True);
                Assert.That(manager.GetBuffer<TimelineRequest>(actor, true).Length, Is.EqualTo(requested));
                Assert.That(manager.HasComponent<BondUnit>(actor), Is.EqualTo(!remove));
                if (!remove) Assert.That(manager.GetComponentData<BondUnit>(actor).Index, Is.EqualTo(Beast + 1));
            }

            timelines.CancelRestore();
            Check();
            Assert.That(timelines.CanRestore(1), Is.False);
            Assert.That(timelines.PrepareRestore(1), Is.False);
            Assert.That(timelines.Restore(2), Is.False);
            Check();
            timelines.Dispose();
            Check();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AChangedPrincipalDoesNotReceiveNamedTimelineRequests(bool removeBinding)
        {
            var settings = Settings(60);
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 120)),
                Actor("Tank", settings, 7, Move("Guard", 1f, 120)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            Entity tank = EntityOf(s, 7);
            CollectionAssert.AreEqual(new[] { "Guard", "Retreat" }, s.SceneClips);
            s.Step();

            if (removeBinding) stage.Entities.RemoveComponent<BondUnit>(beast);
            else stage.Entities.SetComponentData(beast, new BondUnit { Index = Beast + 1 });
            bool resolved = s.TryGetSceneEntity(Beast, out Entity stale);

            Assert.That(s.Say("play_tl", Beast, BondSceneClips.FirstId + 1, 0, BondSvLegoSession.Designer, 10000).Verdict,
                Is.EqualTo(Verdict.Accepted));
            Assert.That(s.Say("play_tl", 7, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000).Verdict,
                Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 6; i++) s.Step();

            Assert.That(Playing(stage, tank), Is.EqualTo(1));
            Assert.That((resolved, stale, Playing(stage, beast)), Is.EqualTo((false, Entity.Null, 0)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AChangedPrincipalCannotSpeakOrEmitNamedEdgesForTheFormerUnit(bool removeBinding)
        {
            var settings = Settings(60);
            using var stage = new Stage(Actor("Beast", settings, Beast, Cheer("boost_power", 80, 60)));
            stage.RunBondCueTracks();
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            s.Step();
            int originalPower = s.Power(Beast);

            var manager = stage.Entities;
            if (removeBinding) manager.RemoveComponent<BondUnit>(beast);
            else manager.SetComponentData(beast, new BondUnit { Index = Beast + 1 });
            ushort actualClipId = manager.GetBuffer<TlTimelineSet>(beast, true)[0].Id;
            manager.GetBuffer<TimelineRequest>(beast).Start(actualClipId);
            int edges = 0;
            for (int i = 0; i < 6; i++)
            {
                s.Step();
                edges += ClipEdges(s).Count;
            }

            Assert.That(Playing(stage, beast), Is.EqualTo(1));
            Assert.That((TimelineCues(s), s.Power(Beast) - originalPower, edges), Is.EqualTo((0, 0, 0)));
            Assert.That(manager.GetComponentData<BondCueInbox>(beast).Count, Is.GreaterThan(0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReturningPrincipalNeedsAResetAndCannotConsumeItsFormerOwnersCues(bool removeBinding)
        {
            var settings = Settings(60);
            using var stage = new Stage(Actor("Beast", settings, Beast, Cheer("boost_power", 80, 60)));
            stage.RunBondCueTracks();
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            var manager = stage.Entities;
            Entity beast = EntityOf(s, Beast);
            var timelines = s.Driver.FindBridge<BondSvTlStageBridge>().Stage;
            s.Step();
            uint snapshot = s.Frame;
            timelines.Capture(snapshot);
            Assert.That(timelines.CanRestore(snapshot), Is.True);
            int originalPower = s.Power(Beast);

            if (removeBinding) manager.RemoveComponent<BondUnit>(beast);
            else manager.SetComponentData(beast, new BondUnit { Index = Beast + 1 });
            s.Step();
            manager.GetBuffer<TimelineRequest>(beast).Start(manager.GetBuffer<TlTimelineSet>(beast, true)[0].Id);
            int edges = 0;
            for (int i = 0; i < 6; i++)
            {
                s.Step();
                edges += ClipEdges(s).Count;
            }
            int foreignPlaying = Playing(stage, beast);
            BondCueInbox held = manager.GetComponentData<BondCueInbox>(beast);

            if (removeBinding) manager.AddComponentData(beast, new BondUnit { Index = Beast });
            else manager.SetComponentData(beast, new BondUnit { Index = Beast });
            bool resolved = s.TryGetSceneEntity(Beast, out Entity stale);
            bool canRestore = timelines.CanRestore(snapshot);
            AdmitResult stop = s.Say("stop_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 2; i++)
            {
                s.Step();
                edges += ClipEdges(s).Count;
            }
            int stillPlaying = Playing(stage, beast);
            int powerChange = s.Power(Beast) - originalPower;
            int spoken = TimelineCues(s);
            BondCueInbox remaining = manager.GetComponentData<BondCueInbox>(beast);

            manager.SetComponentData(beast, LocalTransform.FromPosition(0f, 0f, 27f));
            manager.GetBuffer<TimelineRequest>(beast).Add(TimelineRequest.StopAll(-1));
            int requested = manager.GetBuffer<TimelineRequest>(beast, true).Length;
            bool restored = timelines.Restore(snapshot);
            s.Dispose();
            BondCueInbox afterClose = manager.GetComponentData<BondCueInbox>(beast);

            Assert.That(foreignPlaying, Is.EqualTo(1));
            Assert.That(held.Count, Is.GreaterThan(0), "the independent track reached its own inbox");
            Assert.That(stop.Verdict, Is.EqualTo(Verdict.Accepted), "command admission is not scene ownership");
            Assert.That((resolved, stale, canRestore, restored), Is.EqualTo((false, Entity.Null, false, false)));
            Assert.That((stillPlaying, powerChange, spoken, edges), Is.EqualTo((1, 0, 0, 0)));
            Assert.That(remaining.Count, Is.EqualTo(held.Count));
            Assert.That(afterClose.Count, Is.EqualTo(held.Count));
            for (int i = 0; i < held.Count; i++)
            {
                Assert.That(remaining.At(i), Is.EqualTo(held.At(i)));
                Assert.That(afterClose.At(i), Is.EqualTo(held.At(i)));
            }
            Assert.That(Z(stage, beast), Is.EqualTo(27f));
            Assert.That(manager.GetBuffer<TimelineRequest>(beast, true).Length, Is.EqualTo(requested));

            using var reset = new BondSvLegoSession(settings, stage.World);
            Assert.That(EntityOf(reset, Beast), Is.EqualTo(beast), "a new session can bind the current principal");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ARepeatedCaptureRetiresAnObservedPrincipalWithoutAdvancingTheTimeline(bool removeBinding)
        {
            var settings = Settings(60);
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)),
                Actor("Neighbor", settings, 0, Move("Guard", 1f)));
            stage.Register();
            var manager = stage.Entities;
            using var timelines = BondTlStage.Create(stage.World, new[] { 0, 1, 2 }, 8, 60, null);
            Assert.That(timelines.TryGetEntity(Beast, out Entity beast), Is.True);
            Assert.That(timelines.TryGetEntity(0, out Entity neighbor), Is.True);
            timelines.Capture(1);
            ulong tick = timelines.Clock.Tick;
            Assert.That(timelines.CanRestore(1), Is.True);

            if (removeBinding) manager.RemoveComponent<BondUnit>(beast);
            else manager.SetComponentData(beast, new BondUnit { Index = Beast + 1 });
            timelines.Capture(1);
            Assert.That(timelines.Clock.Tick, Is.EqualTo(tick));
            if (removeBinding) manager.AddComponentData(beast, new BondUnit { Index = Beast });
            else manager.SetComponentData(beast, new BondUnit { Index = Beast });

            Assert.That(timelines.TryGetEntity(Beast, out Entity stale), Is.False);
            Assert.That(stale, Is.EqualTo(Entity.Null));
            Assert.That(timelines.CanRestore(1), Is.False);
            Assert.That(timelines.TryGetEntity(0, out Entity current), Is.True);
            Assert.That(current, Is.EqualTo(neighbor));
        }

        [Test]
        public void ReplacingTheOnlyBoundPlayerProtectsTheReplacementAndAnExistingObserverEvenAtClose()
        {
            var settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            var manager = stage.Entities;
            using var units = manager.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>());
            var original = units.GetSingletonEntity();
            var observer = manager.Instantiate(original);
            manager.RemoveComponent<BondUnit>(observer);
            using var timelines = BondTlStage.Create(stage.World, new[] { 0, 1, 2 }, 8, 20, null);
            timelines.Capture(1);
            manager.DestroyEntity(original);
            var replacement = manager.Instantiate(observer);
            manager.AddComponentData(replacement, new BondUnit { Index = Beast });
            Assert.That(replacement, Is.Not.EqualTo(original));
            manager.SetComponentData(replacement, LocalTransform.FromPosition(0f, 0f, 57f));
            manager.SetComponentData(observer, LocalTransform.FromPosition(0f, 0f, 19f));
            manager.GetBuffer<TimelineRequest>(replacement).Add(TimelineRequest.StopAll(-1));
            manager.GetBuffer<TimelineRequest>(observer).Add(TimelineRequest.StopAll(-1));
            int pending = manager.GetBuffer<TimelineRequest>(replacement, true).Length;
            ulong tick = timelines.Clock.Tick;

            void Check()
            {
                Assert.That(Z(stage, replacement), Is.EqualTo(57f));
                Assert.That(Z(stage, observer), Is.EqualTo(19f));
                Assert.That(manager.GetBuffer<TimelineRequest>(replacement, true).Length, Is.EqualTo(pending));
                Assert.That(manager.GetBuffer<TimelineRequest>(observer, true).Length, Is.EqualTo(pending));
                Assert.That(timelines.Clock.Tick, Is.EqualTo(tick));
            }

            Assert.That(timelines.PrepareRestore(1), Is.False);
            Assert.That(timelines.Restore(1), Is.False);
            Check();
            timelines.Dispose();
            Check();
        }

        [Test]
        public void ReplacingABoundPlayerWithoutChangingTheCountRefusesRewind()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            for (int i = 0; i < 6; i++) s.Step();
            stage.Entities.CompleteAllTrackedJobs();
            Entity beast = EntityOf(s, Beast);
            Entity replacement = stage.Entities.Instantiate(beast);
            stage.Entities.DestroyEntity(beast);
            stage.Entities.AddComponent<Disabled>(replacement);
            Assert.That(s.GoBack(3), Is.False);
            Assert.That(s.Driver.RefusedBy, Does.Contain("was loaded or removed after that frame"));
            Assert.That(stage.Entities.HasComponent<Disabled>(replacement), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ARewindPastTheLoadingOfAnotherObjectIsRefused(bool hideOne)
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            for (int i = 0; i < 6; i++) s.Step();
            stage.Entities.CompleteAllTrackedJobs();
            Entity loaded = stage.Entities.Instantiate(EntityOf(s, Beast));
            if (hideOne) stage.Entities.AddComponent<Disabled>(loaded);
            for (int i = 0; i < 3; i++) s.Step();
            Assert.That(s.GoBack(5), Is.False);
            Assert.That(s.Driver.RefusedBy, Does.Contain("was loaded or removed after that frame"));
            Assert.That(s.GoBack(2), Is.True, "frames after the loading are fine: " + s.Driver.RefusedBy);
        }

        [Test]
        public void ARuleWithoutATargetPlaysNothing()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("First", settings, 0, Move("Retreat", Far)), Actor("Beast", settings, Beast, Move("Cheer", 1f)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Arm(s, "WHEN input HitButton THEN play_tl Retreat to other");
            s.PressInput("HitButton", Beast);
            for (int i = 0; i < 4; i++) s.Step();
            Assert.That(Playing(stage, EntityOf(s, 0)) + Playing(stage, EntityOf(s, Beast)), Is.Zero);
            Assert.That(s.Bond.Stats.DerivedRejected, Is.EqualTo(1));
        }

        [Test]
        public void GoingBackBeforeTheStartPutsTheObjectBack()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            for (int i = 0; i < 3; i++) s.Step();
            Assert.That(s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 6; i++) s.Step();
            Assert.That(Z(stage, beast), Is.GreaterThan(1f));
            Assert.That(s.GoBack(8), Is.True);
            Assert.That((Z(stage, beast), Playing(stage, beast)), Is.EqualTo((0f, 0)));
        }

        [Test]
        public void StopTlStopsItAndAGrantedPlayEndsWhenItIsTakenBack()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 600)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Entity beast = EntityOf(s, Beast);
            Arm(s, "WHEN input HitButton THEN play_tl Retreat");
            Arm(s, "WHEN input JumpButton THEN stop_tl Retreat");
            s.PressInput("HitButton", Beast);
            for (int i = 0; i < 4; i++) s.Step();
            Assert.That(Playing(stage, beast), Is.EqualTo(1));
            s.PressInput("JumpButton", Beast);
            var edges = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                s.Step();
                edges.AddRange(ClipEdges(s));
            }
            Assert.That(Playing(stage, beast), Is.Zero);
            CollectionAssert.AreEqual(new[] { "ClipEnd Retreat " + s.Units[Beast].Name }, edges);

            AdmitResult held = s.Say("play_tl", Beast, BondSceneClips.FirstId, 300, BondSvLegoSession.Designer, 10000);
            Assert.That((held.Verdict, held.Grants), Is.EqualTo((Verdict.Accepted, 1)));
            s.Step();
            Assert.That(Playing(stage, beast), Is.EqualTo(1));
            Assert.That(s.Revoke(held.FirstGrant).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 2; i++) s.Step();
            Assert.That(Playing(stage, beast), Is.Zero);
        }

        [Test]
        public void ARuleThatNamesATimelineTheSceneDoesNotHaveIsRefusedAndListsTheOnesItHas()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far), Move("Cheer", 1f)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            foreach (string rule in new[] { "WHEN input HitButton THEN play_tl IntroClip", "WHEN input HitButton THEN play_tl 7", "WHEN clip LoopClip starts THEN play_tl Retreat" })
            {
                BondSvRuleCheck check = s.CheckRule(rule);
                Assert.That(check.Ok, Is.False, rule);
                Assert.That(check.Summary, Does.Contain("No timeline in this scene is called").And.Contain("It has: Cheer, Retreat."), rule);
                Assert.That(s.ArmRule(rule).Verdict, Is.EqualTo(Verdict.Rejected), rule);
            }
            Assert.That(s.CheckRule("WHEN input HitButton THEN play_tl Retrat").Ok, Is.False);
            foreach ((string rule, string why) in new[]
                     {
                         ("WHEN input HitButton THEN play_tl", "Say which timeline of this scene play_tl means. It has: Cheer, Retreat."),
                         ("WHEN input HitButton THEN stop_tl Retreat for 10 frames", "stop_tl happens at once, so it takes no frames."),
                         ("WHEN input HitButton THEN play_tl Retreat for 601 frames", "play_tl lasts at most 600 frames."),
                         ("WHEN input HitButton THEN boost_power 100000 for 60 frames", "boost_power takes a number from"),
                     })
            {
                BondSvRuleCheck check = s.CheckRule(rule);
                Assert.That((check.Ok, s.ArmRule(rule).Verdict), Is.EqualTo((false, Verdict.Rejected)), rule);
                Assert.That(check.Summary, Does.Contain(why), rule);
            }
            foreach (int clip in new[] { 0, 1, 7, BondSceneClips.FirstId + 2 })
                Assert.That(s.Say("play_tl", Beast, clip, 60, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Rejected), "clip " + clip);
            BondSvRuleCheck good = s.CheckRule("WHEN clip Cheer starts THEN play_tl Retreat AND stop_tl Cheer");
            Assert.That(good.Ok, Is.True, good.Summary);
            Assert.That(good.Exact, Is.EqualTo("WHEN clip Cheer starts THEN play_tl Retreat AND stop_tl Cheer"));
            for (int i = 0; i < Lego.BondGeneratedRules.Count; i++)
                Assert.That(s.PackRuleHash(i, out _), Is.EqualTo(Lego.BondGeneratedRules.Hashes[i]), "pack rules keep their hashes");
        }

        [TestCase("WHEN input HitButton THEN play_tl \"Come Back\"")]
        [TestCase("WHEN clip \"Come Back\" ends THEN play_tl Retreat")]
        [TestCase("WHEN clip Retreat starts THEN play_tl \"Come Back\" for 12 frames AND stop_tl \"Come Back\"")]
        public void AnExactRuleWithSceneNamesChecksToItselfAndToTheSameHash(string rule)
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far), Move("Come Back", 1f)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            BondSvRuleCheck first = s.CheckRule(rule);
            Assert.That(first.Ok, Is.True, first.Summary);
            Assert.That(first.Exact, Is.EqualTo(rule));
            BondSvRuleCheck fromWords = s.CheckRule(first.Words);
            Assert.That((fromWords.Ok, fromWords.Exact), Is.EqualTo((true, rule)), first.Words + " -> " + fromWords.Summary);
            Assert.That(RuleForm.Hash(ref fromWords.Definition), Is.EqualTo(RuleForm.Hash(ref first.Definition)));
        }

        [Test]
        public void ATimelineWithSpacesInItsNamePlaysAndIsHeard()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far), Move("Come Back", 2f, 12)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            Assert.That(s.Driver.FindBridge<BondSvTlBridge>(), Is.Null, "no stand-in timelines next to the scene's own");
            Entity beast = EntityOf(s, Beast);
            Arm(s, "WHEN input HitButton THEN play_tl \"Come Back\"");
            Arm(s, "WHEN clip \"Come Back\" ends THEN play_tl Retreat");
            s.PressInput("HitButton", Beast);
            var edges = new List<string>();
            for (int i = 0; i < 24; i++)
            {
                s.Step();
                edges.AddRange(ClipEdges(s));
            }
            string unit = " " + s.Units[Beast].Name;
            CollectionAssert.AreEqual(new[] { "ClipStart Come Back" + unit, "ClipEnd Come Back" + unit, "ClipStart Retreat" + unit, "ClipEnd Retreat" + unit }, edges);
            Assert.That(Z(stage, beast), Is.EqualTo(Far).Within(0.3f));
        }

        [Test]
        public void AUnitWithoutThatTimelineSaysSoOnceAndKeepsRunning()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)), Actor("Tank", settings, 7, Move("Guard", 1f)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            for (int i = 0; i < 3; i++)
            {
                s.Say("play_tl", 7, BondSceneClips.FirstId + 1, 0, BondSvLegoSession.Designer, 10000);
                s.Say("play_tl", 1, BondSceneClips.FirstId + 1, 0, BondSvLegoSession.Designer, 10000);
                s.Step();
            }
            Assert.That(s.Driver.Trace.Count(t => t.Text.Contains("'Tank' has no timeline called 'Retreat'")), Is.EqualTo(1));
            Assert.That(s.Driver.Trace.Count(t => t.Text.Contains("has no object in the scene")), Is.EqualTo(1));
            Assert.That(Playing(stage, EntityOf(s, 7)) + Playing(stage, EntityOf(s, Beast)), Is.Zero);
        }

        sealed class OtherClock : IRateManager
        {
            public float Timestep { get; set; }
            public int Updates;

            public bool ShouldGroupUpdate(ComponentSystemGroup group)
            {
                Updates++;
                return false;
            }
        }

        [Test]
        public void ASceneWithItsOwnRateManagerKeepsItsLivePlayersAndRequests()
        {
            var settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 120)));
            stage.Register();
            var manager = stage.Entities;
            using var units = manager.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>());
            var beast = units.GetSingletonEntity();
            var playing = manager.GetBuffer<TimelineRequest>(beast);
            playing.Start(manager.GetBuffer<TlTimelineSet>(beast, true)[0].Id);
            for (int i = 0; i < 6; ++i) stage.Group.Update();
            Assert.That(Playing(stage, beast), Is.EqualTo(1));
            float shown = Z(stage, beast);
            manager.GetBuffer<TimelineRequest>(beast).Add(TimelineRequest.StopAll(-1));
            var owner = new OtherClock();
            stage.Group.RateManager = owner;
            LogAssert.Expect(LogType.Error, new Regex("already has a rate manager"));
            using (var session = new BondSvLegoSession(settings, stage.World))
            {
                Assert.That(session.SceneClips, Is.Empty);
                for (int i = 0; i < 4; i++) session.Step();
            }
            Assert.AreSame(owner, stage.Group.RateManager);
            Assert.AreEqual(0, owner.Updates);
            Assert.AreEqual(shown, Z(stage, beast));
            Assert.AreEqual(1, Playing(stage, beast));
            Assert.AreEqual(1, manager.GetBuffer<TimelineRequest>(beast, true).Length);
        }

        [Test]
        public void AReplacementRateManagerKeepsTheRunningPlayerThroughCancelReplayAndClose()
        {
            var settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 120)));
            stage.Register();
            var manager = stage.Entities;
            using var units = manager.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>());
            var beast = units.GetSingletonEntity();
            using var timelines = BondTlStage.Create(stage.World, new[] { 0, 1, 2 }, 8, 20, null);
            timelines.Capture(1);
            Assert.IsTrue(timelines.PrepareRestore(1));
            timelines.BeginReplay();
            manager.GetBuffer<TimelineRequest>(beast).Start(manager.GetBuffer<TlTimelineSet>(beast, true)[0].Id);
            timelines.Capture(4);
            Assert.That(Playing(stage, beast), Is.EqualTo(1));
            float shown = Z(stage, beast);
            Assert.That(shown, Is.GreaterThan(0f));
            manager.GetBuffer<TimelineRequest>(beast).Add(TimelineRequest.StopAll(-1));
            ulong tick = timelines.Clock.Tick;
            var owner = new OtherClock();
            stage.Group.RateManager = owner;
            Assert.IsFalse(timelines.TryGetEntity(Beast, out Entity unbound));
            Assert.AreEqual(Entity.Null, unbound);
            timelines.CancelRestore();
            Assert.IsFalse(timelines.CanRestore(1));
            Assert.IsFalse(timelines.Restore(1));
            timelines.Capture(5);
            timelines.Step(5, null);
            timelines.EndReplay();
            timelines.Clock.RunOneMore();
            timelines.Dispose();
            timelines.Clock.RunOneMore();
            Assert.AreSame(owner, stage.Group.RateManager);
            Assert.AreEqual(0, owner.Updates);
            Assert.AreEqual(tick, timelines.Clock.Tick);
            Assert.AreEqual(shown, Z(stage, beast));
            Assert.AreEqual(1, Playing(stage, beast));
            Assert.AreEqual(1, manager.GetBuffer<TimelineRequest>(beast, true).Length);
        }

        [Test]
        public void ClosingTheSessionPutsTheSceneAndTheClockBack()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            Entity beast;
            using (var s = new BondSvLegoSession(settings, stage.World))
            {
                beast = EntityOf(s, Beast);
                Assert.That(stage.Group.RateManager, Is.InstanceOf<BondTlClock>());
                s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
                for (int i = 0; i < 5; i++) s.Step();
                Assert.That(Z(stage, beast), Is.GreaterThan(0.5f));
                LogAssert.Expect(LogType.Error, new Regex("another playground already runs the timelines"));
                using var second = new BondSvLegoSession(settings, stage.World);
                Assert.That(second.SceneClips, Is.Empty);
            }
            Assert.That(stage.Group.RateManager, Is.Null);
            Assert.That((Z(stage, beast), Playing(stage, beast)), Is.EqualTo((0f, 0)));
            using var next = new BondSvLegoSession(settings, stage.World);
            Assert.That(next.SceneClips.Count, Is.EqualTo(1), "the next session finds the scene again");
        }

        [Test]
        public void ClosingPutsTheRestBackWhenOneObjectIsGone()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far, 120)), Actor("Tank", settings, 7, Move("Guard", 1f)));
            stage.Register();
            Entity beast;
            using (var s = new BondSvLegoSession(settings, stage.World))
            {
                beast = EntityOf(s, Beast);
                s.Say("play_tl", Beast, BondSceneClips.FirstId + 1, 0, BondSvLegoSession.Designer, 10000);
                for (int i = 0; i < 8; i++) s.Step();
                Assert.That(Z(stage, beast), Is.GreaterThan(0.5f));
                stage.Entities.DestroyEntity(EntityOf(s, 7));
            }
            for (int i = 0; i < 3; i++) stage.Group.Update();
            Assert.That((Z(stage, beast), Playing(stage, beast)), Is.EqualTo((0f, 0)));
        }

        [Test]
        public void ClosingRunsNoTimelineWhenThereIsNothingToStop()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)), Actor("Tank", settings, 7, Move("Guard", 1f)));
            stage.Register();
            int waiting;
            Entity beast;
            using (var s = new BondSvLegoSession(settings, stage.World))
            {
                beast = EntityOf(s, Beast);
                stage.Entities.DestroyEntity(EntityOf(s, 7));
                stage.Entities.GetBuffer<TimelineRequest>(beast).Add(TimelineRequest.StopAll(-1));
                waiting = stage.Entities.GetBuffer<TimelineRequest>(beast).Length;
            }
            Assert.That(stage.Entities.GetBuffer<TimelineRequest>(beast).Length, Is.EqualTo(waiting), "somebody else's request still waits");
        }

        [Test]
        public void TheWorldMayCloseBeforeTheSession()
        {
            BondSvLegoWorldSettings settings = Settings();
            var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            stage.Register();
            using var s = new BondSvLegoSession(settings, stage.World);
            s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 5; i++) s.Step();
            stage.Dispose();
            Assert.That(s.TryGetSceneEntity(Beast, out _), Is.False);
            s.Say("play_tl", Beast, BondSceneClips.FirstId, 0, BondSvLegoSession.Designer, 10000);
            for (int i = 0; i < 5; i++) s.Step();
            Assert.That(s.GoBack(2), Is.False, "the timelines of a closed world cannot go back");
        }

        [Test]
        public void WithoutABondUnitTheOldWorldStays()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var world = new World("Empty");
            using var s = new BondSvLegoSession(settings, world);
            Assert.That(s.SceneClips, Is.Empty);
            Assert.That(s.Driver.FindBridge<BondSvTlBridge>(), Is.Not.Null);
            Assert.That(s.CheckRule("WHEN input HitButton THEN play_tl IntroClip").Ok, Is.True);
        }

        [Test]
        public void TheSceneIsLoadingUntilItsTimelinesAreRegistered()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)));
            Assert.That(BondSvLegoSession.SceneIsLoading(stage.World), Is.True);
            stage.Register();
            Assert.That(BondSvLegoSession.SceneIsLoading(stage.World), Is.False);
            Assert.That(BondSvLegoSession.SceneIsLoading(null), Is.False);
        }

        [Test]
        public void TwoObjectsForOneUnitAndAUnitOutsideTheCastSayWhatToChange()
        {
            BondSvLegoWorldSettings settings = Settings();
            using var stage = new Stage(Actor("Beast", settings, Beast, Move("Retreat", Far)), Actor("Twin", settings, Beast, Move("Cheer", 1f)));
            stage.Register();
            stage.Entities.AddComponentData(stage.Entities.CreateEntity(), new BondUnit { Index = 99 });
            LogAssert.Expect(LogType.Error, new Regex("Two objects are unit 2"));
            LogAssert.Expect(LogType.Error, new Regex("is unit 99, but the cast has 8 units"));
            using var s = new BondSvLegoSession(settings, stage.World);
            Assert.That(s.SceneClips.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheBakerAndTheInspectorNameWhatIsMissing()
        {
            GameObject lost = Actor("Lost", null, 0);
            LogAssert.Expect(LogType.Error, new Regex("Bond Unit on 'Lost' has no World Settings"));
            using (new Stage(lost)) { }
            List<string> problems = BondUnitAuthoringEditor.Problems(lost.GetComponent<BondUnitAuthoring>());
            foreach (string words in new[] { "Assign World Settings", "Add a Playable Director", "not in a SubScene" })
                Assert.That(problems.Any(p => p.Contains(words)), Is.True, words + " in: " + string.Join(" / ", problems));

            GameObject wrong = Actor("Wrong", Settings(), 50, Move("Retreat", Far));
            LogAssert.Expect(LogType.Error, new Regex("is unit 50, but the cast of 'Test World' has 8 units"));
            using (new Stage(wrong)) { }
            Assert.That(BondUnitAuthoringEditor.CastNames(Settings())[Beast], Is.EqualTo("2  beast"));
        }
    }
}
