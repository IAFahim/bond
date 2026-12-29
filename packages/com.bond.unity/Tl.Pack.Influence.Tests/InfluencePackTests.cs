using System;
using System.Collections.Generic;
using NUnit.Framework;
using Tl.Unity;
using Unity.Entities;

namespace Tl.Pack.Influence.Tests
{
    public class InfluencePackTests
    {
        const ulong Pinned = 11516826260619357116UL;
        const int Rows = 8;
        const int Steps = 600;

        static uint Next(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        static ulong Mix(ulong h, int v) { var s = new global::Tl.TlStateHash { Value = h }; s.Int(v); return s.Value; }

        [Test]
        public void ThePackStateIsAComponentAndItsKindsRunAsJobs()
        {
            var pack = typeof(InfluenceAura).Assembly;
            Assert.IsTrue(typeof(IComponentData).IsAssignableFrom(typeof(Emission)));
            Assert.IsNotNull(pack.GetType("Tl.Generated.TlAuto_Tl_Pack_Influence_Jobs"));
        }

        [Test]
        public void GlowEmitsTheSameOneHundredTwentyRowsAsTheGameObjectAndDotNet()
        {
            using var library = TlLibrary.FromBytes(InfluenceLibraryBytes.Bytes());
            using var world = new World("Glow");
            var entities = world.EntityManager;
            library.Publish(entities);
            var tick = world.CreateSystem<TimelineKindTickSystem>();
            var apply = world.CreateSystem(typeof(TlKindSystem<>).MakeGenericType(
                typeof(InfluenceAura).Assembly.GetType("Tl.Generated.TlAuto_Tl_Pack_Influence_Jobs", true)));
            var types = new List<ComponentType>
            {
                typeof(global::Tl.Unity.Playback), typeof(global::Tl.Unity.TimelineRequest),
                typeof(global::Tl.Unity.TimelinePlaying), typeof(Emission)
            };
            types.AddRange(InfluenceAuraKind.Types);
            types.AddRange(InfluenceMarkKind.Types);
            var actor = entities.CreateEntity(types.ToArray());
            entities.SetComponentEnabled<global::Tl.Unity.TimelinePlaying>(actor, false);
            InfluenceAuraKind.Init(entities, actor);
            InfluenceMarkKind.Init(entities, actor);
            entities.GetBuffer<global::Tl.Unity.TimelineRequest>(actor).Add(global::Tl.Unity.TimelineRequest.Start(0, 1, 0));
            var hash = global::Tl.TlStateHash.Begin();
            for (var i = 0; i < 120; i++)
            {
                tick.Update(world.Unmanaged);
                apply.Update(world.Unmanaged);
                entities.CompleteAllTrackedJobs();
                var row = entities.GetComponentData<Emission>(actor);
                hash.Int(row.AuraGain);
                hash.Int(row.MarksLeft);
                hash.Int(row.MarkGainSum);
                hash.Int(row.MarkTicksSum);
            }
            Assert.AreEqual(4169231634847587705UL, hash.Value);
        }

        [Test]
        public void SixHundredMixedStepsGiveTheDotNetHashAndAllocateNothingWarm()
        {
            using var library = TlLibrary.FromBytes(InfluenceLibraryBytes.Bytes());
            using var world = new World("TlInfluencePack");
            var entities = world.EntityManager;
            library.Publish(entities);
            var pack = typeof(InfluenceAura).Assembly;
            var tick = world.CreateSystem<TimelineKindTickSystem>();
            var apply = world.CreateSystem(typeof(TlKindSystem<>).MakeGenericType(pack.GetType("Tl.Generated.TlAuto_Tl_Pack_Influence_Jobs", true)));
            var rows = new Entity[Rows];
            for (var e = 0; e < Rows; e++)
            {
                var types = new List<ComponentType> { typeof(global::Tl.Unity.Playback), typeof(global::Tl.Unity.TimelineRequest), typeof(global::Tl.Unity.TimelinePlaying), typeof(Emission) };
                types.AddRange(InfluenceAuraKind.Types);
                types.AddRange(InfluenceMarkKind.Types);
                rows[e] = entities.CreateEntity(types.ToArray());
                entities.SetComponentEnabled<global::Tl.Unity.TimelinePlaying>(rows[e], false);
                InfluenceAuraKind.Init(entities, rows[e]);
                InfluenceMarkKind.Init(entities, rows[e]);
            }
            var step = entities.CreateEntityQuery(typeof(global::Tl.Unity.TimelineStep));
            var forwardNow = true;
            var rng = 0x6D2B79F5u;
            var h = global::Tl.TlStateHash.Seed;
            var glowed = false;
            var marked = false;
            long warm = 0;
            for (var s = 0; s < Steps; s++)
            {
                var forward = !(s >= 300 && s < 340);
                if (forward != forwardNow)
                {
                    step.SetSingleton(new global::Tl.Unity.TimelineStep { Forward = forward });
                    forwardNow = forward;
                }
                for (var e = 0; e < Rows; e++)
                {
                    var r = Next(ref rng);
                    switch (r & 7)
                    {
                        case 0:
                            entities.GetBuffer<global::Tl.Unity.TimelineRequest>(rows[e]).Add(global::Tl.Unity.TimelineRequest.Start(0, (ushort)(1 + (r >> 8) % 3), 0));
                            break;
                        case 1:
                            if (((r >> 8) & 3) == 0) entities.GetBuffer<global::Tl.Unity.TimelineRequest>(rows[e]).Add(global::Tl.Unity.TimelineRequest.Stop(0, (ushort)(1 + (r >> 10) % 3)));
                            break;
                        case 2:
                            if (((r >> 8) & 31) == 0) entities.GetBuffer<global::Tl.Unity.TimelineRequest>(rows[e]).Add(global::Tl.Unity.TimelineRequest.StopAll(0));
                            break;
                    }
                }
                var before = GC.GetAllocatedBytesForCurrentThread();
                tick.Update(world.Unmanaged);
                apply.Update(world.Unmanaged);
                entities.CompleteAllTrackedJobs();
                var delta = GC.GetAllocatedBytesForCurrentThread() - before;
                if (s >= 100) warm += delta;
                for (var e = 0; e < Rows; e++)
                {
                    var emission = entities.GetComponentData<Emission>(rows[e]);
                    glowed |= emission.AuraGain != 0;
                    marked |= emission.MarksLeft != 0;
                    h = Mix(Mix(Mix(Mix(h, emission.AuraGain), emission.MarksLeft), emission.MarkGainSum), emission.MarkTicksSum);
                }
            }
            Assert.IsTrue(glowed);
            Assert.IsTrue(marked);
            Assert.AreEqual(0L, warm);
            Assert.AreEqual(Pinned, h);
        }
    }
}
