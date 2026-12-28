using System;
using NUnit.Framework;
using Tl.Generated;
using Tl.Pack.Influence;
using Tl.Unity;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.TestTools.Constraints;
using UnityEngine.Timeline;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;
#if BOND_GI_ENTITIES
using GiWorld = global::Gi.World;
#endif

namespace Bond.Influence.Tests
{
    public sealed class InfluenceGameObjectTests
    {
        sealed class Stage : IDisposable
        {
            public readonly TimelineAsset Timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            public readonly PlayableDirector Player;
            public readonly TlDirector Host;
            readonly GameObject root = new GameObject("Influence");

            public Stage()
            {
                Timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
                Timeline.fixedDuration = 10;
                Player = root.AddComponent<PlayableDirector>();
                Player.playOnAwake = false;
                Player.timeUpdateMode = DirectorUpdateMode.Manual;
                Player.playableAsset = Timeline;
                Host = root.AddComponent<TlDirector>();
            }

            public GameObject Actor()
            {
                var actor = new GameObject("Emitter", typeof(TlAura), typeof(TlMark));
                actor.transform.SetParent(root.transform, false);
                actor.transform.position = new Vector3(0.5f, 2, 0.5f);
                return actor;
            }

            TlTrack Clip(GameObject actor, int start, int length, TlClipData data)
            {
                var track = Timeline.CreateTrack<TlTrack>(null, data.GetType().Name);
                track.Template = data;
                Player.SetGenericBinding(track, actor);
                var clip = track.CreateClip<TlClip>();
                clip.start = start / 60.0;
                clip.duration = length / 60.0;
                ((TlClip)clip.asset).Data = data;
                return track;
            }

            public TlTrack Aura(GameObject actor, int start, int length, int gain, AnimationCurve envelope = null) =>
                Clip(actor, start, length, new Tl_Pack_Influence_AuraClip_TlData
                {
                    Gain = gain, Envelope = envelope ?? AnimationCurve.Constant(0, 1, 1)
                });

            public TlTrack Mark(GameObject actor, int start, int length, int gain, int ticks) =>
                Clip(actor, start, length, new Tl_Pack_Influence_MarkClip_TlData { Gain = gain, Ticks = ticks });

            public void At(int tick)
            {
                Player.time = tick / 60.0;
                Player.Evaluate();
                Assert.IsNull(Host.BindingError);
                Assert.AreEqual(tick, Host.Tick);
            }

            public void Dispose()
            {
                Host.Stop();
                Object.DestroyImmediate(root);
                foreach (var output in Timeline.GetOutputTracks())
                {
                    foreach (var clip in output.GetClips())
                        Object.DestroyImmediate(clip.asset);
                    Object.DestroyImmediate(output);
                }
                Object.DestroyImmediate(Timeline);
            }
        }

        [Test]
        public void GlowMatchesEveryRowOfThePortableInfluenceBake()
        {
            using var stage = new Stage();
            var actor = stage.Actor();
            var aura = actor.GetComponent<TlAura>();
            var marks = actor.GetComponent<TlMark>();
            var ramp = default(global::Tl.TlCurve);
            for (var i = 0; i < global::Tl.TlCurve.Samples; i++)
                ramp[i] = i / (float)(global::Tl.TlCurve.Samples - 1);
            stage.Aura(actor, 10, 80, 12, TlCurveAuthoring.Curve(ramp));
            stage.Aura(actor, 40, 30, 5);
            stage.Mark(actor, 20, 1, 9, 240);
            stage.Mark(actor, 60, 1, -4, 30);
            var state = global::Tl.TlStateHash.Begin();
            for (var tick = 0; tick < 120; tick++)
            {
                stage.At(tick);
                var read = marks.Current;
                state.Int(aura.GainAt(stage.Host.Tick));
                state.Int(read.MarksLeft);
                state.Int(read.MarkGainSum);
                state.Int(read.MarkTicksSum);
            }
            Assert.AreEqual(4169231634847587705UL, state.Value);
        }

        [Test]
        public void SixHundredTicksMatchCombinedAurasAndSimultaneousStartPulses()
        {
            using var stage = new Stage();
            var actor = stage.Actor();
            var aura = actor.GetComponent<TlAura>();
            var marks = actor.GetComponent<TlMark>();
            stage.Aura(actor, 0, 120, 6);
            stage.Aura(actor, 30, 120, -2);
            stage.Mark(actor, 0, 80, 4, 30);
            stage.Mark(actor, 30, 2, -1, 90);
            stage.Mark(actor, 30, 6, 5, 60);
            stage.Mark(actor, 599, 1, -7, 1);
            for (var tick = 0; tick < 600; tick++)
            {
                stage.At(tick);
                var wanted = new Emission
                {
                    AuraGain = (tick < 120 ? 6 : 0) - (tick >= 30 && tick < 150 ? 2 : 0),
                    MarksLeft = tick < 30 ? 1 : tick < 599 ? 3 : 4,
                    MarkGainSum = tick < 30 ? 4 : tick < 599 ? 8 : 1,
                    MarkTicksSum = tick < 30 ? 30 : tick < 599 ? 180 : 181
                };
                var read = marks.Current;
                read.AuraGain = aura.GainAt(stage.Host.Tick);
                Assert.AreEqual(wanted, read, "tick " + tick);
            }
            stage.At(29);
            Assert.AreEqual(1, marks.Current.MarksLeft);
            stage.At(30);
            Assert.AreEqual(3, marks.Current.MarksLeft);
            stage.Host.Stop();
            Assert.AreEqual(default(Emission), marks.Current);
            Assert.AreEqual(0, aura.GainAt(30));
        }

        [Test]
        public void ADescendingAuthoredCurveUsesThePackRoundingAtEverySample()
        {
            using var stage = new Stage();
            var actor = stage.Actor();
            var curve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            var authored = new AuraClip { Gain = -7, Envelope = TlCurveAuthoring.Sample(curve) };
            stage.Aura(actor, 0, 4, authored.Gain, curve);
            var aura = actor.GetComponent<TlAura>();
            for (ushort tick = 0; tick < 4; tick++)
            {
                stage.At(tick);
                var frame = new global::Tl.TlFrame<AuraClip>(
                    new global::Tl.Frame<global::Tl.TlNoSettings<AuraClip>, AuraClip>(
                        default, in authored, tick, 4, tick, 0, global::Tl.FrameFlags.None));
                Assert.AreEqual(AuraTrack.AuraGainThisTick(in frame), aura.GainAt(tick));
            }
        }

        [Test]
        public void RebindingRestoresThePreviousActorAndReplaysTheNewOne()
        {
            using var stage = new Stage();
            var first = stage.Actor();
            var second = stage.Actor();
            var aura = stage.Aura(first, 0, 4, -7, AnimationCurve.Constant(0f, 1f, 0.5f));
            var mark = stage.Mark(first, 1, 1, 8, 60);
            stage.At(2);
            Assert.AreEqual(-4, first.GetComponent<TlAura>().GainAt(2));
            Assert.AreEqual(8, first.GetComponent<TlMark>().Current.MarkGainSum);
            stage.Player.SetGenericBinding(aura, second);
            stage.Player.SetGenericBinding(mark, second);
            stage.Player.RebuildGraph();
            stage.At(2);
            Assert.AreEqual(0, first.GetComponent<TlAura>().GainAt(2));
            Assert.AreEqual(default(Emission), first.GetComponent<TlMark>().Current);
            Assert.AreEqual(-4, second.GetComponent<TlAura>().GainAt(2));
            Assert.AreEqual(8, second.GetComponent<TlMark>().Current.MarkGainSum);
            second.GetComponent<TlMark>().enabled = false;
            Assert.AreEqual(default(Emission), second.GetComponent<TlMark>().Current);
            Assert.AreEqual(-4, second.GetComponent<TlAura>().GainAt(2));
            stage.Host.enabled = false;
            Assert.AreEqual(0, second.GetComponent<TlAura>().GainAt(2));
        }

        [Test]
        public void WarmAuraAndMarkSamplesAllocateNothing()
        {
            using var stage = new Stage();
            var actor = stage.Actor();
            stage.Aura(actor, 0, 100, 3);
            stage.Mark(actor, 1, 1, 4, 3);
            stage.Mark(actor, 10, 1, 8, 4);
            stage.At(8);
            TestDelegate sample = () => stage.Host.Seek(10 / 60.0);
            Assert.That(sample, Is.Not.AllocatingGCMemory());
            Assert.AreEqual(2, actor.GetComponent<TlMark>().Current.MarksLeft);
        }

#if BOND_GI_ENTITIES
        [TestCase(false)]
        [TestCase(true)]
        public void AReusedGiSlotNeverReceivesAnotherActorsReadsWritesOrRelease(bool sparse)
        {
            using var stage = new Stage();
            var actor = stage.Actor();
            var point = actor.transform.position;
            var field = actor.AddComponent<BondInfluenceGrid>();
            field.OwnGain = 2;
            stage.Aura(actor, 0, 10, 3);
            stage.Mark(actor, 1, 1, 8, 8);
            stage.Mark(actor, 2, 1, 4, 4);
            stage.At(0);
            Assert.AreEqual(5, field.Sample(point));
            var captured = (GiWorld.Token)typeof(BondInfluenceGrid)
                .GetField("token", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(field);
            Assert.IsTrue(GiWorld.Free(captured.WorldId));
            var world = GiWorld.New();
            var revision = GiWorld.Revision(world);
            try
            {
                Assert.AreEqual(captured.WorldId, world);
                Assert.AreNotEqual(captured.RevisionAtCapture, revision);
                var grid = global::Gi.Grid.New(world, 6, -32, -32, 64f);
                var layer = global::Gi.Layer.New(world);
                var stamp = global::Gi.Stamp.Box(world, 1, 1, 1);
                GiWorld.Place(world, layer, point.x, point.z, stamp, 11);
                GiWorld.Process(world);
                if (!sparse)
                    Assert.AreEqual(5, field.Sample(point));
                stage.At(2);
                Assert.AreEqual(14, field.Sample(point));
                Assert.AreEqual(14, field.Sample(point));
                stage.At(0);
                Assert.AreEqual(5, field.Sample(point));
                field.enabled = false;
                Assert.AreEqual(revision, GiWorld.Revision(world));
                Assert.AreEqual(1, GiWorld.Tick(world));
                Assert.AreEqual(11, GiWorld.QueryAt(world, grid, layer, point.x, point.z));
            }
            finally
            {
                if (GiWorld.Revision(world) == revision)
                    GiWorld.Free(world);
            }
        }

        [Test]
        public void ChangingTheDirectorAtTheSameTickAndDisablingNeverReplayAPreviousPulse()
        {
            using var a = new Stage();
            using var b = new Stage();
            var actor = a.Actor();
            var point = actor.transform.position;
            var field = actor.AddComponent<BondInfluenceGrid>();
            a.Aura(actor, 0, 6, 3);
            a.Mark(actor, 0, 1, 8, 8);
            b.Aura(b.Actor(), 0, 6, 4);
            a.At(0);
            b.At(0);
            Assert.AreEqual(10, field.Sample(point));
            field.Director = b.Host;
            Assert.AreEqual(0, field.Sample(point));
            field.Director = a.Host;
            Assert.AreEqual(0, field.Sample(point));
            a.At(2);
            a.At(0);
            Assert.AreEqual(10, field.Sample(point));
            field.enabled = false;
            Assert.AreEqual(0, field.Sample(point));
            field.enabled = true;
            Assert.AreEqual(3, field.Sample(point));
            actor.transform.SetParent(b.Host.transform, true);
            Assert.AreSame(a.Host, field.Director);
            Assert.AreEqual(3, field.Sample(point));
            a.Host.Stop();
            b.Host.Stop();
            field.Director = b.Host;
            b.Aura(actor, 0, 3, 2);
            b.Mark(actor, 0, 1, 4, 4);
            b.At(0);
            Assert.AreEqual(5, field.Sample(point));
        }

        [Test]
        public void AnInheritedDirectorFollowsReparentingAndReleasesOldMarks()
        {
            using var a = new Stage();
            using var b = new Stage();
            var actor = a.Actor();
            var field = actor.AddComponent<BondInfluenceGrid>();
            a.Mark(actor, 0, 1, 6, 6);
            b.Aura(b.Actor(), 0, 3, 1);
            a.At(0);
            b.At(0);
            Assert.AreEqual(5, field.Sample(actor.transform.position));
            actor.transform.SetParent(b.Host.transform, true);
            Assert.AreEqual(b.Host, field.Director);
            Assert.AreEqual(0, field.Sample(actor.transform.position));
            actor.transform.SetParent(null, true);
            try
            {
                Assert.IsNull(field.Director);
                Assert.AreEqual(0, field.Sample(actor.transform.position));
            }
            finally
            {
                actor.transform.SetParent(a.Host.transform, true);
            }
        }

        [Test]
        public void ARealGiFieldCombinesSameTickMarksOnceAndFadesThroughEmptyTicks()
        {
            using var stage = new Stage();
            var actor = stage.Actor();
            var point = actor.transform.position;
            var field = actor.AddComponent<BondInfluenceGrid>();
            field.OwnGain = 2;
            stage.Aura(actor, 0, 2, 20);
            stage.Mark(actor, 2, 3, 5, 2);
            stage.Mark(actor, 2, 4, 3, 6);
            stage.At(0);
            Assert.AreEqual(16, field.Sample(point));
            Assert.AreEqual(0, field.Sample(point + Vector3.right));
            stage.At(2);
            Assert.AreEqual(8, field.Sample(point));
            Assert.AreEqual(8, field.Sample(point));
            actor.transform.position = point + Vector3.right * 2;
            stage.At(3);
            Assert.AreEqual(4, field.Sample(point));
            Assert.AreEqual(2, field.Sample(actor.transform.position));
            stage.At(5);
            Assert.AreEqual(0, field.Sample(point));
            actor.transform.position = point;
            stage.At(2);
            Assert.AreEqual(8, field.Sample(point));
            stage.At(1);
            Assert.AreEqual(16, field.Sample(point));
            stage.Host.Stop();
            Assert.AreEqual(0, field.Sample(point));
        }

        [Test]
        public void SparseQueriesAcrossASkipEqualDenseSamplingAndActorsReleaseIndependently()
        {
            using var a = new Stage();
            using var b = new Stage();
            var one = a.Actor();
            var two = b.Actor();
            var point = one.transform.position;
            var first = one.AddComponent<BondInfluenceGrid>();
            var second = two.AddComponent<BondInfluenceGrid>();
            foreach (var stage in new[] { a, b })
            {
                var actor = stage == a ? one : two;
                stage.Aura(actor, 1, 4, 3);
                stage.Mark(actor, 0, 1, 8, 8);
                stage.Mark(actor, 2, 1, 4, 4);
            }
            for (var tick = 0; tick <= 3; tick++)
            {
                a.At(tick);
                Assert.Greater(first.Sample(point), 0);
            }
            b.At(3);
            Assert.AreEqual(9, first.Sample(point));
            Assert.AreEqual(first.Sample(point), second.Sample(point));
            first.enabled = false;
            Assert.AreEqual(0, first.Sample(point));
            Assert.AreEqual(9, second.Sample(point));
            b.Host.enabled = false;
            Assert.AreEqual(0, second.Sample(point));
        }
#endif
    }
}
