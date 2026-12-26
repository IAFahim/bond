using System;
using System.Text.Json;
using Bond.Elements;
using Bond.Unity.Elements.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Bond.Unity.Elements.Tests
{
    public sealed class BondElementsExportTests
    {
        static TextAsset Data(string file) =>
            AssetDatabase.LoadAssetAtPath<TextAsset>(BondElementsPlaygroundBuilder.DataFolder + file);

        [Test]
        public void ExportedSectionsRunTheAuthoredCommandAndRejectUnknownSceneIds()
        {
            var root = new GameObject();
            root.SetActive(false);
            var stage = root.AddComponent<BondElementsStage>();
            stage.World = ScriptableObject.CreateInstance<BondElementsWorld>();
            stage.Materials = ScriptableObject.CreateInstance<BondElementsMaterials>();
            stage.Tuning = ScriptableObject.CreateInstance<BondElementsTuning>();
            stage.Presentation = ScriptableObject.CreateInstance<BondElementsPresentation>();
            try
            {
                stage.Law = Data("elements.sv.json");
                stage.Materials.Fill(ElementsJson.Materials(Data("materials.json").text), null);
                stage.Tuning.Fill(ElementsJson.Tuning(Data("glue.json").text));
                stage.World.Fill(ElementsJson.Scene(Data("scene.json").text));
                stage.World.Script.Clear();
                stage.Presentation.FlickerFrames = 2;
                stage.Presentation.OverlayFull = 100;
                var thing = root.AddComponent<BondElementsThing>();
                thing.SceneId = "spark.1";
                thing.Group = "spark";
                thing.Material = "wood";
                thing.Mass = 1;
                thing.Body = root.AddComponent<MeshRenderer>();
                root.transform.position = new Vector3(2, 1, 3);
                stage.Things.Add(thing);
                stage.World.Script.Add(new BondElementsWorld.ScriptRow { Target = thing.SceneId, Verb = "light", Amount = 600 });
                stage.Tuning.SpreadHeat = true;
                stage.Tuning.SpreadNeighbours = 4;
                stage.Tuning.SpreadShare = 0.25f;
                stage.Tuning.SpreadDecay = 1f;
                stage.Tuning.SpreadWindPerMps = 0f;
                Assert.That(Assert.Throws<ArgumentException>(() => BondElementsExport.Stage(stage)).Message, Does.Contain("heatSpread"));
                stage.Tuning.SpreadShare = 0.125f;
                stage.Tuning.SpreadWindPerMps = 0.0625f;
                stage.Tuning.SpreadDecay = 0.25f + 1f / 65536f;
                Assert.Throws<ArgumentException>(() => BondElementsExport.Stage(stage));
                stage.Tuning.SpreadDecay = 0.25f;
                string text = BondElementsExport.Stage(stage);
                Assert.AreEqual(text, BondElementsExport.Stage(stage));
                using var document = JsonDocument.Parse(text);
                var data = document.RootElement;
                var materials = ElementsJson.Materials(data.GetProperty("materials").GetRawText());
                var tuning = ElementsJson.Tuning(data.GetProperty("glue").GetRawText());
                var scene = ElementsJson.Scene(data.GetProperty("scene").GetRawText());
                Assert.AreEqual(0.125f, tuning.HeatSpread.Share);
                Assert.AreEqual(0.25f, tuning.HeatSpread.Decay);
                Assert.AreEqual(0.0625f, tuning.HeatSpread.WindPerMps);
                Assert.AreEqual(2, scene.Things[0].Position.x);
                Assert.AreEqual(1, scene.Water.Count);
                using var session = new ElementsSession(stage.Law.text, materials, tuning, scene);
                session.Run(3);
                Assert.That(session.Lane(session.RowOf(thing.SceneId), session.Ids.Heat), Is.GreaterThan(0));
                stage.Things.Add(thing);
                Assert.Throws<ArgumentException>(() => BondElementsExport.Stage(stage));
                stage.Things.RemoveAt(1);
                stage.World.Script[0].Target = "missing";
                Assert.Throws<ArgumentException>(() => BondElementsExport.Stage(stage));
                stage.World.Script[0].Target = thing.SceneId;
                stage.World.Gravity = new Vector3(0, float.NaN, 0);
                Assert.Throws<ArgumentException>(() => BondElementsExport.Stage(stage));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stage.World);
                UnityEngine.Object.DestroyImmediate(stage.Materials);
                UnityEngine.Object.DestroyImmediate(stage.Tuning);
                UnityEngine.Object.DestroyImmediate(stage.Presentation);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
