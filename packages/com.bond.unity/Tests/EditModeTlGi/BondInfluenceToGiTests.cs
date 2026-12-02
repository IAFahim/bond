using Gi.Entities;
using NUnit.Framework;
using Tl.Pack.Influence;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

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
        public void TheAuraDrivesTheEmitterGainAndMarksReachGisPulseQueueAtTheEntity()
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
            Assert.AreEqual(11, entities.GetComponentData<GiEmitter>(walker).Gain);
            Assert.AreEqual(4, entities.GetComponentData<GiEmitter>(bystander).Gain);
            Assert.AreEqual(0, queue.Count);

            entities.SetComponentData(walker, new Emission { AuraGain = 0, MarksLeft = 1, MarkGainSum = -6, MarkTicksSum = 45 });
            system.Update(world.Unmanaged);
            entities.CompleteAllTrackedJobs();
            Assert.AreEqual(0, entities.GetComponentData<GiEmitter>(walker).Gain);
            Assert.AreEqual(1, queue.Count);
            var mark = queue.Dequeue();
            Assert.AreEqual((2, 3), ((int)mark.Layer.Index, (int)mark.Stamp.Index));
            Assert.AreEqual((12f, -3f), (mark.X, mark.Y));
            Assert.AreEqual((-6, 45, true), ((int)mark.Gain, (int)mark.Ticks, mark.FadeOut));

            system.Update(world.Unmanaged);
            entities.CompleteAllTrackedJobs();
            Assert.AreEqual(0, queue.Count);
        }
    }
}
