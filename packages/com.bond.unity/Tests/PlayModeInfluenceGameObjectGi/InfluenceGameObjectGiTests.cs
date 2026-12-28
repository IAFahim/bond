using NUnit.Framework;
using UnityEngine;
using GiWorld = global::Gi.World;
using Stage = Bond.Influence.Tests.InfluenceGameObjectTests.Stage;

namespace Bond.Influence.Tests
{
    public sealed class InfluenceGameObjectGiTests
    {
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
    }
}
