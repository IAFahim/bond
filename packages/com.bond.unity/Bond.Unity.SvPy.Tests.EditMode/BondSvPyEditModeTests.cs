using Bond.Unity.Sv.Py;
using Bond.Unity.SvLego;
using NUnit.Framework;
using UnityEngine;

namespace Bond.Unity.SvPy.Tests.EditMode
{
    public sealed class BondSvPyEditModeTests
    {
        static BondSvLegoSession NewSession(out BondPyStageSettings stage)
        {
            var settings = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            stage = ScriptableObject.CreateInstance<BondPyStageSettings>();
            settings.PhysicsStage = stage;
            return new BondSvLegoSession(settings);
        }

        static float HeightOf(BondSvLegoSession session, int unit)
        {
            Assert.That(session.TryGetBodyPlace(unit, out Vector3 place, out _), Is.True);
            return place.y;
        }

        [Test]
        public void EveryUnitStandsOnThePyGroundOnItsRing()
        {
            using var s = NewSession(out BondPyStageSettings stage);
            Assert.That(s.HasPhysics, Is.True);
            for (int unit = 0; unit < s.Units.Count; unit++)
            {
                Assert.That(s.TryGetBodyPlace(unit, out Vector3 place, out _), Is.True);
                Assert.That(place.y, Is.EqualTo(stage.UnitHalfSize.y).Within(1e-4f));
                float x = (s.Units[unit].PlaceX - stage.CentrePlace) * stage.MetresPerPlace;
                Assert.That(place.x, Is.EqualTo(x).Within(1e-4f));
            }
        }

        [Test]
        public void LaunchLiftsTheTargetAndRewindPutsItBack()
        {
            using var s = NewSession(out _);
            const int unit = 2;
            s.Step();
            Assert.That(s.Frame, Is.EqualTo(1u));
            float standing = HeightOf(s, unit);
            Assert.That(s.Say("launch", unit, 6000, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Bond.Verdict.Accepted));
            for (int i = 0; i < 6; i++) s.Step();
            float airborne = HeightOf(s, unit);
            Assert.That(airborne, Is.GreaterThan(standing + 0.2f));
            Assert.That(HeightOf(s, 0), Is.EqualTo(standing).Within(0.05f));

            Assert.That(s.GoBack(6), Is.True);
            Assert.That(s.Frame, Is.EqualTo(1u));
            Assert.That(HeightOf(s, unit), Is.EqualTo(standing));
            for (int i = 0; i < 6; i++) s.Step();
            Assert.That(HeightOf(s, unit), Is.EqualTo(airborne));
        }

        [Test]
        public void TeleportToTheMiddleEntersThePadAndArmedTriggerRuleFires()
        {
            using var s = NewSession(out _);
            Assert.That(s.ArmRule("WHEN trigger Pad entered THEN boost_power 50 for 120 frames").Verdict, Is.EqualTo(Bond.Verdict.Accepted));
            int power = s.Power(1);
            Assert.That(s.Say("teleport", 1, 0, 0, BondSvLegoSession.Designer, 10000).Verdict, Is.EqualTo(Bond.Verdict.Accepted));
            for (int i = 0; i < 6; i++) s.Step();
            Assert.That(s.Power(1), Is.EqualTo(power + 50));
        }

        [Test]
        public void NoStageNoPhysics()
        {
            var settings = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            using var s = new BondSvLegoSession(settings);
            Assert.That(s.HasPhysics, Is.False);
            Assert.That(s.TryGetBodyPlace(0, out _, out _), Is.False);
        }
    }
}
