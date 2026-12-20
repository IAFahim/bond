using Gi.Entities;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Tl.Pack.Influence;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bond.Influence.Tests
{
    public sealed class BondInfluenceToGiTests
    {
        [Test]
        public void AMarkLeftOnTheTimelineIsSentToGiOnceAndARewindSendsNothing()
        {
            var sent = default(BondMarksSentToGi);
            var oneScent = new Emission { MarksLeft = 1, MarkGainSum = 9, MarkTicksSum = 240 };
            Assert.IsTrue(BondInfluenceRules.TryMarkToSend(oneScent, ref sent, out var gain, out var ticks));
            Assert.AreEqual((9, 240), ((int)gain, (int)ticks));
            Assert.IsFalse(BondInfluenceRules.TryMarkToSend(oneScent, ref sent, out _, out _));

            var rewoundToNoMarks = default(Emission);
            Assert.IsFalse(BondInfluenceRules.TryMarkToSend(rewoundToNoMarks, ref sent, out _, out _));
            Assert.AreEqual(0, sent.MarksLeft);

            var twoInOneTick = new Emission { MarksLeft = 2, MarkGainSum = 5, MarkTicksSum = 270 };
            Assert.IsTrue(BondInfluenceRules.TryMarkToSend(twoInOneTick, ref sent, out gain, out ticks));
            Assert.AreEqual((5, 135), ((int)gain, (int)ticks));
        }

        [Test]
        public void ATimelineGainPastGisSixteenIsClampedToItNotWrapped()
        {
            var gisLimit = System.Type.GetType("Gi.ValidationRules, Gi", true)
                .GetField("MaxGain", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetRawConstantValue();
            Assert.AreEqual(gisLimit, BondInfluenceRules.GiGainLimit, "bond's limit is the gain Gi applies");
            Assert.AreEqual(16, BondInfluenceRules.GiGainFromTimeline(17));
            Assert.AreEqual(16, BondInfluenceRules.GiGainFromTimeline(1000));
            Assert.AreEqual(-16, BondInfluenceRules.GiGainFromTimeline(-1000));
            Assert.AreEqual(-7, BondInfluenceRules.GiGainFromTimeline(-7));
        }

        [Test]
        public void TheAuraAddsToTheEmittersOwnGainAndMarksReachGisPulseQueueAtTheEntity()
        {
            using var world = new World("BondInfluenceToGi");
            var entities = world.EntityManager;
            using var queue = new NativeQueue<GiPulse>(Allocator.Persistent);
            entities.CreateSingleton(new GiPulseSingleton { Queue = queue });
            var emitter = new GiEmitter { Layer = new GiLayerKey(2), Stamp = new GiStampKey(3), Gain = 4 };
            var walker = entities.CreateEntity(typeof(Emission), typeof(GiEmitter), typeof(LocalToWorld));
            entities.SetComponentData(walker, emitter);
            entities.SetComponentData(walker, new LocalToWorld { Value = float4x4.Translate(new float3(12f, 1f, -3f)) });
            var bystander = entities.CreateEntity(typeof(GiEmitter), typeof(LocalToWorld));
            entities.SetComponentData(bystander, emitter);
            var system = world.CreateSystem<BondInfluenceToGiSystem>();

            entities.SetComponentData(walker, new Emission { AuraGain = 11 });
            system.Update(world.Unmanaged);
            entities.CompleteAllTrackedJobs();
            Assert.AreEqual(15, entities.GetComponentData<GiEmitter>(walker).Gain, "the emitter's own 4 plus the clip's 11");
            Assert.AreEqual(4, entities.GetComponentData<BondEmitterOwnGain>(walker).Gain);
            Assert.AreEqual(4, entities.GetComponentData<GiEmitter>(bystander).Gain);
            Assert.IsFalse(entities.HasComponent<BondEmitterOwnGain>(bystander));
            Assert.AreEqual(0, queue.Count);

            entities.SetComponentData(walker, new Emission { AuraGain = 0, MarksLeft = 1, MarkGainSum = -6, MarkTicksSum = 45 });
            system.Update(world.Unmanaged);
            entities.CompleteAllTrackedJobs();
            Assert.AreEqual(4, entities.GetComponentData<GiEmitter>(walker).Gain, "an idle clip leaves the emitter at its own gain");
            Assert.AreEqual(1, queue.Count);
            var mark = queue.Dequeue();
            Assert.AreEqual((2, 3), ((int)mark.Layer.Index, (int)mark.Stamp.Index));
            Assert.AreEqual((12f, -3f), (mark.X, mark.Y));
            Assert.AreEqual((-6, 45, true), ((int)mark.Gain, (int)mark.Ticks, mark.FadeOut));

            system.Update(world.Unmanaged);
            entities.CompleteAllTrackedJobs();
            Assert.AreEqual(0, queue.Count);
        }
    
        [Test]
        public void AnAuraPastGisLimitIsWrittenAsTheLimitAndSaidOnce()
        {
            using var world = new World("BondInfluenceToGiClamp");
            var entities = world.EntityManager;
            var walker = entities.CreateEntity(typeof(Emission), typeof(GiEmitter), typeof(LocalToWorld));
            entities.SetComponentData(walker, new GiEmitter { Gain = 6 });
            var copy = world.CreateSystem<BondInfluenceToGiSystem>();
            var warn = world.CreateSystem<BondInfluenceWarningSystem>();

            var said = CountWarnings("asks for more than Gi's limit of 16");
            entities.SetComponentData(walker, new Emission { AuraGain = 14 });
            LogAssert.Expect(LogType.Warning, new Regex("limit of 16"));
            copy.Update(world.Unmanaged);
            entities.CompleteAllTrackedJobs();
            warn.Update(world.Unmanaged);
            Assert.AreEqual(16, entities.GetComponentData<GiEmitter>(walker).Gain);
            Assert.IsTrue(entities.GetComponentData<BondEmitterOwnGain>(walker).Clamped);

            entities.SetComponentData(walker, new Emission { AuraGain = 20 });
            copy.Update(world.Unmanaged);
            entities.CompleteAllTrackedJobs();
            warn.Update(world.Unmanaged);
            Assert.AreEqual(16, entities.GetComponentData<GiEmitter>(walker).Gain);
            Assert.AreEqual(1, said.Stop(), "the clamp is said once per object");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AnAuthoredEmitterIsNotMissingWhenEnabledOrPaused(bool enabled)
        {
            using var world = new World("BondInfluenceEmitterPresent");
            var entities = world.EntityManager;
            var walker = entities.CreateEntity(typeof(Emission), typeof(GiEmitter));
            entities.SetName(walker, "Walker With Emitter");
            entities.SetComponentEnabled<GiEmitter>(walker, enabled);
            var warn = world.CreateSystem<BondInfluenceWarningSystem>();

            var said = CountWarnings("'Walker With Emitter'");
            warn.Update(world.Unmanaged);
            warn.Update(world.Unmanaged);
            Assert.AreEqual(0, said.Stop());
        }

        [Test]
        public void InfluenceClipsWithoutAnEmitterAreSaidOnce()
        {
            using var world = new World("BondInfluenceWithoutEmitter");
            var entities = world.EntityManager;
            var lone = entities.CreateEntity(typeof(Emission));
            entities.SetName(lone, "Lone Walker");
            var warn = world.CreateSystem<BondInfluenceWarningSystem>();

            var said = CountWarnings("'Lone Walker'");
            LogAssert.Expect(LogType.Warning, new Regex("Lone Walker.*Gi Emitter Authoring"));
            warn.Update(world.Unmanaged);
            warn.Update(world.Unmanaged);
            Assert.AreEqual(1, said.Stop(), "a missing emitter is said once");
        }

        // Other worlds in the editor can log their own Bond warnings while a test
        // runs, so the tests count only the warnings about their own objects.
        static WarningCount CountWarnings(string about) => new WarningCount(about);

        sealed class WarningCount
        {
            readonly string about;
            int count;

            public WarningCount(string about)
            {
                this.about = about;
                Application.logMessageReceived += Seen;
            }

            void Seen(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Warning && message.Contains(about)) count++;
            }

            public int Stop()
            {
                Application.logMessageReceived -= Seen;
                return count;
            }
        }
    }
}
