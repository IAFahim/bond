using Bond;
using System.Collections.Generic;
using Bond.Lego;
using Bond.Unity.Sv;
using Bond.Unity.SvLego;
using Bond.Unity.Sv.Gi;
using Bond.Unity.Sv.Sa;
using Bond.Unity.Sv.Tl;
using Bond.Unity.Timeline;
using LegoPackSv;
using NUnit.Framework;
using Sv.Unity;
using Tl;
using Tl.Unity;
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

        private static void AssertPlaying(BondTlWorld world, uint slot, params (ushort Timeline, uint Key)[] expected)
        {
            Entity entity = world.SlotToEntity[slot];
            EntityManager manager = world.EcsWorld.EntityManager;
            var playbacks = manager.GetBuffer<global::Tl.Unity.Playback>(entity, true);
            var side = manager.GetBuffer<PlaybackSideState>(entity, true);
            var playing = new List<(ushort Timeline, uint Key)>();
            for (int i = 0; i < playbacks.Length; i++)
            {
                var playback = playbacks[i];
                if (playback.Timeline == 0 || (playback.Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) != 0)
                    continue;
                uint key = 0;
                for (int j = 0; j < side.Length; j++)
                    if (side[j].Slot == i) key = side[j].InstanceKey;
                playing.Add((playback.Timeline, key));
            }
            CollectionAssert.AreEquivalent(expected, playing);
        }

        [Test]
        public void GrantCloseStopsOnlyItsInstanceAndRewindRestoresBothKeys()
        {
            using var s = NewSession();
            var tl = s.Driver.FindBridge<BondSvTlBridge>().World;
            const int unit = 1;
            uint slot = (uint)s.Units[unit].Slot;

            AdmitResult first = s.Say("play_tl", unit, 1, 60, BondSvLegoSession.Designer, 10000);
            AdmitResult second = s.Say("play_tl", unit, 1, 60, BondSvLegoSession.Designer, 10000);
            Assert.That((first.Verdict, first.FirstGrant), Is.EqualTo((Verdict.Accepted, 1u)));
            Assert.That((second.Verdict, second.FirstGrant), Is.EqualTo((Verdict.Accepted, 2u)));
            s.Step();
            AssertPlaying(tl, slot, (1, 1u), (1, 2u));

            Assert.That(s.Revoke(first.FirstGrant).Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step();
            AssertPlaying(tl, slot, (1, 2u));

            Assert.That(s.GoBack(1), Is.True);
            Assert.That(s.Frame, Is.EqualTo(1u));
            AssertPlaying(tl, slot, (1, 1u), (1, 2u));
            s.Step();
            AssertPlaying(tl, slot, (1, 2u));
        }

        [TestCase(0u, OpFlags.None)]
        [TestCase(0u, OpFlags.Undo)]
        [TestCase(17u, OpFlags.None)]
        public void StopWithoutGrantUndoStopsEveryInstanceOfTheTimeline(uint grant, OpFlags flags)
        {
            const uint slot = 1;
            using var tl = new BondTlWorld(new[] { (int)slot });
            var start = new BondOp { Kind = (OpKind)BondPorts.TlStart, A = 1 };
            tl.Handle(ref start, slot);
            start.Grant = 17;
            tl.Handle(ref start, slot);
            start.Grant = 0;
            start.A = 2;
            tl.Handle(ref start, slot);
            tl.Step(null);
            AssertPlaying(tl, slot, (1, 0u), (1, 17u), (2, 0u));

            var stop = new BondOp { Kind = (OpKind)BondPorts.TlStop, A = 1, Grant = grant, Flags = flags };
            tl.Handle(ref stop, slot);
            tl.Step(null);
            AssertPlaying(tl, slot, (2, 0u));

            stop.A = 0;
            tl.Handle(ref stop, slot);
            tl.Step(null);
            AssertPlaying(tl, slot);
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
        public void EveryLegoHostVerbIsTakenByABridgeAndAPortNoneTakesIsNot()
        {
            using var s = NewSession();
            for (int v = 0; v < s.Verbs.Count; v++)
            {
                ushort verb = (ushort)v;
                Recipe recipe = s.RecipeOf(verb);
                if (recipe != Recipe.HostOp && recipe != Recipe.HostGrant) continue;
                byte port;
                unsafe
                {
                    port = (byte)s.Tables.Tables.Verbs[v].HostKind;
                }
                if (BondPorts.IsPy(port)) continue;
                Assert.That(s.Driver.HostTakes(port), Is.True, s.Verbs[v]);
            }
            Assert.That(s.Driver.HostTakes(BondPorts.KernelSetParam), Is.False);
            Assert.That(s.Driver.HostTakes(BondPorts.PyImpulse), Is.False, "py's ports are taken only with a Physics Stage (Bond.Unity.SvPy.Tests.EditMode)");
            Assert.That(s.Driver.HostTakes(BondPorts.GiStamp), Is.True);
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
        public void WithoutABondGiAuraInTheSceneAurasGoToBondsOwnField()
        {
            using var world = new World("bond-gi-no-aura");
            using var s = new BondSvLegoSession(ScriptableObject.CreateInstance<BondSvLegoWorldSettings>(), world);
            Assert.That(s.Driver.FindBridge<BondSvGiBridge>(), Is.Not.Null);
            Assert.That(s.Driver.FindBridge<BondSvGiSceneBridge>(), Is.Null);
        }

        [Test]
        public void ABondGiAuraSendsAurasToTheScenesFieldAndHoldsThemWhileThatFieldIsNotRunning()
        {
            using var world = new World("bond-gi-scene-aura");
            Entity aura = world.EntityManager.CreateEntity(typeof(BondGiAura));
            world.EntityManager.SetComponentData(aura, new BondGiAura { Gain = 4, AreaThreshold = 1 });
            using var s = new BondSvLegoSession(ScriptableObject.CreateInstance<BondSvLegoWorldSettings>(), world);
            var gi = s.Driver.FindBridge<BondSvGiSceneBridge>();
            Assert.That(gi, Is.Not.Null);
            Assert.That(s.Driver.FindBridge<BondSvGiBridge>(), Is.Null);

            Assert.That(s.Say("place_aura", 0, 0, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step();
            s.Step();
            Assert.That(gi.DroppedWhileNotRunning, Is.EqualTo(1));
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
        public void ARuleOnAMotionHearsOnlyTheMotionAndARuleOnATimelineOnlyTheTimeline()
        {
            using var s = NewSession();
            const int motionUnit = 3, timelineUnit = 4;
            Assert.That(s.ArmRule("WHEN clip motion_1 starts THEN boost_power 5 for 60 frames").Verdict, Is.EqualTo(Verdict.Accepted));
            Assert.That(s.ArmRule("WHEN clip IntroClip starts THEN boost_power 7 for 60 frames").Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step();
            int motionBefore = s.Power(motionUnit), timelineBefore = s.Power(timelineUnit);

            Assert.That(s.Say("play_motion", motionUnit, 1, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            Assert.That(s.Say("play_tl", timelineUnit, 1, 30, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 4; i++) s.Step();

            Assert.That(s.Power(motionUnit), Is.EqualTo(motionBefore + 5));
            Assert.That(s.Power(timelineUnit), Is.EqualTo(timelineBefore + 7));
        }

        [Test]
        public void UndoStopsTheMotionAndRemoveAuraTakesTheAuraAway()
        {
            using var s = NewSession();
            var sa = s.Driver.FindBridge<BondSvSaBridge>();
            var gi = s.Driver.FindBridge<BondSvGiBridge>();
            const int unit = 2;
            int slot = s.Units[unit].Slot;

            Assert.That(s.Say("play_motion", unit, 1, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            Assert.That(s.Say("place_aura", unit, 0, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 3; i++) s.Step();
            Assert.That(sa.State.IsPlaying(slot, 1), Is.True);
            Assert.That(gi.State.QuerySlot(slot), Is.GreaterThan(0));

            Assert.That(s.Say("remove_aura", unit, 0, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            Assert.That(s.Say("undo", unit, 0, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Verdict.Accepted));
            for (int i = 0; i < 3; i++) s.Step();
            Assert.That(sa.State.IsPlaying(slot, 1), Is.False);
            Assert.That(gi.State.QuerySlot(slot), Is.EqualTo(0));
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
