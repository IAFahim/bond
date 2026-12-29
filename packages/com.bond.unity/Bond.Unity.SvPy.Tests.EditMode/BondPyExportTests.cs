using System;
using System.Text.Json;
using Bond.Unity.Sv.Py;
using Bond.Unity.SvLego;
using Bond.Unity.SvLego.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Bond.Unity.SvPy.Tests.EditMode
{
    public sealed class BondPyExportTests
    {
        [Test]
        public void OptionalStageUsesPackNamesAndOrderedAnchors()
        {
            var world = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            var stage = ScriptableObject.CreateInstance<BondPyStageSettings>();
            try
            {
                world.PhysicsStage = stage;
                stage.Anchors[1] = new Vector3(2, 7, 8);
                using var json = JsonDocument.Parse(BondLegoExport.World(world));
                var physics = json.RootElement.GetProperty("physicsStage");
                Assert.AreEqual("Ground", physics.GetProperty("groundTouch").GetString());
                Assert.AreEqual("Pad", physics.GetProperty("padTrigger").GetString());
                Assert.AreEqual(7, physics.GetProperty("anchors")[1].GetProperty("y").GetSingle());
                stage.PadTrigger = 456;
                Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
                stage.PadTrigger = -1;
                stage.UnitMass = float.PositiveInfinity;
                Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stage);
                UnityEngine.Object.DestroyImmediate(world);
            }
        }
    }
}
