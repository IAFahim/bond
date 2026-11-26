using Bond.Lego;
using Bond.Unity.Sv;
using Bond.Unity.SvLego;
using Bond.Unity.Sv.Gi;
using Bond.Unity.Sv.Sa;
using Bond.Unity.Sv.Tl;
using LegoPackSv;
using NUnit.Framework;
using Sv.Unity;
using Unity.Entities;
using UnityEngine;

namespace Bond.Unity.SvBridges.Tests.EditMode
{
    public sealed class BondSvBridgesEditModeTests
    {
        private static BondSvLegoSession NewSession()
        {
            var settings = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            return new BondSvLegoSession(settings);
        }

        [Test]
        public void SessionAutoAttachesTlGiAndSaBridges()
        {
            using var s = NewSession();
            Assert.That(s.Driver.FindBridge<BondSvTlBridge>(), Is.Not.Null);
            Assert.That(s.Driver.FindBridge<BondSvGiBridge>(), Is.Not.Null);
            Assert.That(s.Driver.FindBridge<BondSvSaBridge>(), Is.Not.Null);
        }

        [Test]
        public void PlayTlDrivesTlUnityEntitiesRaisesClipEdgesAndRewindsExactly()
        {
            using var s = NewSession();
            var tl = s.Driver.FindBridge<BondSvTlBridge>();
            Assert.That(tl, Is.Not.Null);

            Assert.That(s.ArmRule("WHEN clip IntroClip starts THEN boost_power 15 for 60 frames").Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step();

            const int unit = 1;
            int basePower = s.Power(unit);
            Assert.That(s.Say("play_tl", unit, 1, 30, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));

            for (int i = 0; i < 10; i++) s.Step();
            Assert.That(tl.World.IsPlaying((uint)s.Units[unit].Slot, 1), Is.True, "play_tl started timeline 1 on unit entity");
            Assert.That(s.Power(unit), Is.EqualTo(basePower + 15), "ClipStart edge fired Bond rule into sv");

            ulong expectedDigest = s.World.Digest();
            ulong expectedBond = s.Bond.StateHash();
            int expectedTick = tl.World.TickOf((uint)s.Units[unit].Slot, 1);
            Assert.That(expectedTick, Is.GreaterThan(0));

            Assert.That(s.GoBack(10), Is.True);
            Assert.That(tl.World.IsPlaying((uint)s.Units[unit].Slot, 1), Is.False, "GoBack restored tl.unity prior to play_tl");
            Assert.That(s.Power(unit), Is.EqualTo(basePower), "GoBack undid ClipStart rule grant");

            while (s.Frame < 11) s.Step();
            Assert.That(s.World.Digest(), Is.EqualTo(expectedDigest));
            Assert.That(s.Bond.StateHash(), Is.EqualTo(expectedBond));
            Assert.That(tl.World.TickOf((uint)s.Units[unit].Slot, 1), Is.EqualTo(expectedTick));
        }

        [Test]
        public void PlaceAuraDrivesGiEntitiesRaisesAreaEnterAndRewindsExactly()
        {
            using var s = NewSession();
            var gi = s.Driver.FindBridge<BondSvGiBridge>();
            Assert.That(gi, Is.Not.Null);

            Assert.That(s.ArmRule("WHEN area FireZone entered THEN boost_power 20 for 60 frames").Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step();

            const int unit = 2;
            int slot = s.Units[unit].Slot;
            int basePower = s.Power(unit);
            Assert.That(gi.State.QuerySlot(slot), Is.EqualTo(0));

            Assert.That(s.Say("place_aura", unit, 0, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 10; i++) s.Step();

            short val = gi.State.QuerySlot(slot);
            Assert.That(val, Is.GreaterThan(0), "place_aura deposited Gi influence at unit position");
            Assert.That(s.Power(unit), Is.EqualTo(basePower + 20), "AreaEnter edge fired Bond rule into sv");

            ulong expectedDigest = s.World.Digest();
            ulong expectedBond = s.Bond.StateHash();

            Assert.That(s.GoBack(10), Is.True);
            Assert.That(gi.State.QuerySlot(slot), Is.EqualTo(0), "GoBack restored Gi world snapshot cleanly");
            Assert.That(s.Power(unit), Is.EqualTo(basePower));

            while (s.Frame < 11) s.Step();
            Assert.That(gi.State.QuerySlot(slot), Is.EqualTo(val));
            Assert.That(s.World.Digest(), Is.EqualTo(expectedDigest));
            Assert.That(s.Bond.StateHash(), Is.EqualTo(expectedBond));
        }

        [Test]
        public void PlayMotionDrivesSaAnimationAndRewindsExactly()
        {
            using var s = NewSession();
            var sa = s.Driver.FindBridge<BondSvSaBridge>();
            Assert.That(sa, Is.Not.Null);

            const int unit = 0;
            int slot = s.Units[unit].Slot;
            s.Step();
            Assert.That(s.Say("play_motion", unit, 0, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 10; i++) s.Step();

            float timeBefore = sa.State.NormalizedTime(slot, 0);
            Assert.That(sa.State.IsPlaying(slot, 0), Is.True);
            Assert.That(timeBefore, Is.GreaterThan(0f));

            Assert.That(s.GoBack(10), Is.True);
            Assert.That(sa.State.IsPlaying(slot, 0), Is.False);

            while (s.Frame < 11) s.Step();
            Assert.That(sa.State.IsPlaying(slot, 0), Is.True);
            Assert.That(sa.State.NormalizedTime(slot, 0), Is.EqualTo(timeBefore));
        }

        [Test]
        public void MultiLibraryEcsRewindAndReplayIsBitExactAcrossSvTlGiSaAndBond()
        {
            using var world = new World("bond-multi-lib-ecs-test");
            var sim = world.GetOrCreateSystemManaged<SimulationSystemGroup>();
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<SvStepSystem>());
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<BondSvApplySystem>());
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<BondSvObserveSystem>());
            sim.SortSystems();

            using var s = NewSession();
            s.Driver.StepsPerSecond = 0f;
            Entity svHandle = SvEntities.Publish(world.EntityManager, s.World);
            Entity bondHandle = BondSvEntities.Publish(world.EntityManager, s.Driver);
            try
            {
                var tl = s.Driver.FindBridge<BondSvTlBridge>();
                var gi = s.Driver.FindBridge<BondSvGiBridge>();
                var sa = s.Driver.FindBridge<BondSvSaBridge>();
                Assert.That(tl, Is.Not.Null);
                Assert.That(gi, Is.Not.Null);
                Assert.That(sa, Is.Not.Null);

                Assert.That(s.ArmRule("WHEN clip IntroClip starts THEN boost_power 12 for 60 frames").Verdict, Is.EqualTo(Verdict.Accepted));
                Assert.That(s.ArmRule("WHEN area FireZone entered THEN boost_power 18 for 60 frames").Verdict, Is.EqualTo(Verdict.Accepted));
                sim.Update();

                const int unit = 1;
                int slot = s.Units[unit].Slot;
                s.Say("hit", unit, 30, 0, BondSvLegoSession.Designer, 10000);
                s.Say("play_tl", unit, 1, 20, BondSvLegoSession.Designer, 10000);
                s.Say("place_aura", unit, 0, 0, BondSvLegoSession.Designer, 10000);
                s.Say("play_motion", unit, 0, 0, BondSvLegoSession.Designer, 10000);
                for (int i = 0; i < 8; i++) sim.Update();

                s.PressInput("HitButton", unit);
                for (int i = 0; i < 8; i++) sim.Update();

                ulong expectedDigest = s.World.Digest();
                ulong expectedBond = s.Bond.StateHash();
                short expectedGi = gi.State.QuerySlot(slot);
                int expectedTlTick = tl.World.TickOf((uint)slot, 1);
                float expectedSaTime = sa.State.NormalizedTime(slot, 0);

                Assert.That(expectedGi, Is.GreaterThan(0));
                Assert.That(expectedTlTick, Is.GreaterThan(0));
                Assert.That(expectedSaTime, Is.GreaterThan(0f));

                Assert.That(s.RewindAndReplay(14), Is.True);
                Assert.That(s.World.Digest(), Is.EqualTo(expectedDigest));
                Assert.That(s.Bond.StateHash(), Is.EqualTo(expectedBond));
                Assert.That(gi.State.QuerySlot(slot), Is.EqualTo(expectedGi));
                Assert.That(tl.World.TickOf((uint)slot, 1), Is.EqualTo(expectedTlTick));
                Assert.That(sa.State.NormalizedTime(slot, 0), Is.EqualTo(expectedSaTime));
            }
            finally
            {
                BondSvEntities.Unpublish(world.EntityManager, bondHandle);
                SvEntities.Unpublish(world.EntityManager, svHandle);
            }
        }
    }
}
