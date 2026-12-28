using Bond;
using NUnit.Framework;
using Tl.Generated;
using Tl.Unity;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using GC = System.GC;
using Object = UnityEngine.Object;

namespace Bond.Unity.Timeline.Tests.PlayMode
{
    public sealed class BondCommandActorTests
    {
        TimelineAsset timeline;
        GameObject root;
        PlayableDirector player;
        TlDirector director;
        BondPlaygroundConfig config;

        [SetUp]
        public void SetUp()
        {
            config = BondPlaygroundConfig.CreateRuntimeDefault();
            timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = 4;
            root = new GameObject("Bond");
            player = root.AddComponent<PlayableDirector>();
            player.playOnAwake = false;
            player.timeUpdateMode = DirectorUpdateMode.Manual;
            player.playableAsset = timeline;
            director = root.AddComponent<TlDirector>();
        }

        TlBondCommand Actor()
        {
            var actor = new GameObject("Unit").AddComponent<TlBondCommand>();
            actor.transform.SetParent(root.transform, false);
            actor.Config = config;
            return actor;
        }

        TlTrack Command(TlBondCommand actor, int start, ushort verb, int amount, Who who = Who.Me, int frames = 0, BondCueAction action = BondCueAction.Command, long key = 0)
        {
            var track = timeline.CreateTrack<TlTrack>(null, "Command");
            var data = new Bond_Unity_Timeline_BondCommandClip_TlData
            {
                Action = action, Verb = verb, Who = who, Amount = amount, Frames = frames,
                Choice = new BondCueChoice { PresetKey = key }
            };
            track.Template = data;
            player.SetGenericBinding(track, actor.gameObject);
            var clip = track.CreateClip<TlClip>();
            clip.start = start / 60.0;
            clip.duration = 5 / 60.0;
            ((TlClip)clip.asset).Data = data;
            return track;
        }

        void At(int tick)
        {
            director.Seek(tick / 60.0);
            Assert.IsNull(director.BindingError);
            Assert.AreEqual(tick, director.Tick);
        }

        [TearDown]
        public void TearDown()
        {
            director.Stop();
            Object.DestroyImmediate(root);
            foreach (var track in timeline.GetOutputTracks())
            {
                foreach (var clip in track.GetClips())
                    Object.DestroyImmediate(clip.asset);
                Object.DestroyImmediate(track);
            }
            Object.DestroyImmediate(timeline);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void StartsApplyOncePerActorAndReplayFromInitialHealth()
        {
            var first = Actor();
            var second = Actor();
            second.TargetSlot = 1;
            Command(first, 2, BondArenaIds.VerbHit, 37);
            Command(first, 11, BondArenaIds.VerbHeal, 8);
            Command(second, 2, BondArenaIds.VerbHit, 16);
            Command(second, 4, BondArenaIds.VerbHit, 20, Who.MyTarget);
            Command(second, 5, BondArenaIds.VerbHit, config.Verbs.HitMax + 1);
            for (int pass = 0; pass < 3; pass++)
            {
                At(1);
                Assert.AreEqual(100, first.Health);
                Assert.AreEqual(100, second.Health);
                At(2);
                At(2);
                At(8);
                Assert.AreEqual(63, first.Health);
                Assert.AreEqual(84, second.Health);
                Assert.AreEqual(80, second.Unit(1).Health);
                Assert.AreEqual(100, first.Unit(1).Health);
                At(30);
                Assert.AreEqual(71, first.Health);
                Assert.AreEqual(84, second.Health);
                At(7);
                Assert.AreEqual(63, first.Health);
            }
            director.Stop();
            Assert.AreEqual(100, first.Health);
            Assert.AreEqual(100, second.Health);
            At(30);
            Assert.AreEqual(71, first.Health);
        }

        [Test]
        public void RebindDisableAndDestroyReleaseOnlyTheBoundActor()
        {
            var first = Actor();
            var second = Actor();
            var track = Command(first, 0, BondArenaIds.VerbHit, 25);
            Command(first, 1, BondArenaIds.VerbHit, 6);
            At(2);
            Assert.AreEqual(69, first.Health);
            player.SetGenericBinding(track, second.gameObject);
            player.RebuildGraph();
            At(2);
            Assert.AreEqual(94, first.Health);
            Assert.AreEqual(75, second.Health);
            second.enabled = false;
            Assert.AreEqual(100, second.Health);
            At(3);
            Assert.AreEqual(100, second.Health);
            Object.DestroyImmediate(second);
            At(4);
            Assert.AreEqual(94, first.Health);
            director.enabled = false;
            Assert.AreEqual(100, first.Health);
        }

        [Test]
        public void SameActorRestartUsesTheAssignedHealthAndVerbSettings()
        {
            var actor = Actor();
            var settings = config.Settings;
            settings.InitialHp = 42;
            settings.MaxHp = 54;
            config.Settings = settings;
            var verbs = config.Verbs;
            verbs.HitDefault = 14;
            config.Verbs = verbs;
            Command(actor, 0, BondArenaIds.VerbHit, 0);
            Command(actor, 8, BondArenaIds.VerbHeal, 50);
            for (int pass = 0; pass < 2; pass++)
            {
                At(0);
                Assert.AreEqual(28, actor.Health);
                At(9);
                Assert.AreEqual(54, actor.Health);
                director.Stop();
                Assert.AreEqual(42, actor.Health);
            }
        }

        [Test]
        public void ShieldAbsorbsDamageAndExpiresDuringGaps()
        {
            var actor = Actor();
            Command(actor, 0, BondArenaIds.VerbShield, 38, frames: 10);
            Command(actor, 3, BondArenaIds.VerbHit, 15);
            Command(actor, 14, BondArenaIds.VerbHit, 15);
            At(5);
            Assert.AreEqual(100, actor.Health);
            Assert.AreEqual(23, actor.Unit(0).Shield);
            At(15);
            Assert.AreEqual(85, actor.Health);
            Assert.AreEqual(0, actor.Unit(0).Shield);
            At(5);
            Assert.AreEqual(23, actor.Unit(0).Shield);
        }

        [Test]
        public void LibraryPresetStrikesTheLocalTeamAndPackCommandsReportTheirHost()
        {
            var actor = Actor();
            actor.Presets = BondPresetLibrary.CreateRuntimeDefault();
            try
            {
                long key = BondPresetLibrary.PresetKey(actor.Presets.Presets[0].Id);
                Command(actor, 1, 0, 0, action: BondCueAction.Preset, key: key);
                Command(actor, 6, 0, 20, action: BondCueAction.PackCommand);
                At(2);
                Assert.AreEqual(100, actor.Health);
                Assert.AreEqual(55, actor.Unit(1).Health);
                Assert.AreEqual(55, actor.Unit(2).Health);
                At(8);
                StringAssert.Contains("Pack Command", actor.BindingIssue);
                Assert.AreEqual(100, actor.Health);
            }
            finally
            {
                Object.DestroyImmediate(actor.Presets);
            }
        }

        [Test]
        public void BackwardSeekReloadsEditedAndReplacedSettings()
        {
            var actor = Actor();
            Command(actor, 0, BondArenaIds.VerbHit, 20);
            At(6);
            Assert.AreEqual(80, actor.Health);
            var settings = config.Settings;
            settings.InitialHp = 60;
            config.Settings = settings;
            At(1);
            Assert.AreEqual(40, actor.Health);
            At(5);
            var replacement = BondPlaygroundConfig.CreateRuntimeDefault();
            try
            {
                actor.Config = replacement;
                At(0);
                Assert.AreEqual(80, actor.Health);
            }
            finally
            {
                Object.DestroyImmediate(replacement);
            }
        }

        [Test]
        public void WarmCommandCrossingAllocatesNothing()
        {
            var actor = Actor();
            Command(actor, 0, BondArenaIds.VerbHit, 12);
            Command(actor, 10, BondArenaIds.VerbHeal, 3);
            At(8);
            long before = GC.GetAllocatedBytesForCurrentThread();
            director.Seek(10 / 60.0);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, bytes);
            Assert.AreEqual(91, actor.Health);
        }
    }
}
