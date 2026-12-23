#if UNITY_EDITOR
using System.Collections;
using Bond.Elements;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bond.Unity.Elements.Tests
{
    public sealed class BondElementsPlayModeTests
    {
        const string Folder = "Packages/com.bond.unity/Runtime/Elements/";

        static TextAsset Read(string file)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + file);
            Assert.That(asset, Is.Not.Null, Folder + file);
            return asset;
        }

        [UnityTest]
        public IEnumerator FireSpreadsAcrossTheFieldWhileTheSoakedCrateStaysWet()
        {
            var root = new GameObject("Elements test");
            root.SetActive(false);
            var materials = ScriptableObject.CreateInstance<BondElementsMaterials>();
            var tuning = ScriptableObject.CreateInstance<BondElementsTuning>();
            var world = ScriptableObject.CreateInstance<BondElementsWorld>();
            var presentation = ScriptableObject.CreateInstance<BondElementsPresentation>();
            try
            {
                var layout = ElementsJson.Scene(Read("Data/scene.json").text);
                world.Fill(layout);
                materials.Fill(ElementsJson.Materials(Read("Data/materials.json").text), null);
                tuning.Fill(ElementsJson.Tuning(Read("Data/glue.json").text));
                JsonUtility.FromJsonOverwrite(Read("appearance.json").text, presentation);

                var stage = root.AddComponent<BondElementsStage>();
                stage.Law = Read("Data/elements.sv.json");
                stage.Materials = materials;
                stage.Tuning = tuning;
                stage.World = world;
                stage.Presentation = presentation;
                stage.Load(layout, null, null);
                root.SetActive(true);

                var session = stage.Session;
                Assert.That(session, Is.Not.Null);
                Assert.That(session.Count, Is.EqualTo(layout.Things.Count));
                int soaked = session.RowOf("crate.soaked");
                Assert.That(soaked, Is.GreaterThanOrEqualTo(0));
                for (int i = 0; i < 300; i++)
                {
                    session.Tick();
                    Assert.That(session.Level(soaked, session.Ids.OnFire), Is.False);
                }

                int burning = stage.CountWhere("grass", session.Ids.OnFire);
                int spent = stage.CountWhere("grass", session.Ids.BurnedOut);
                Assert.That(burning + spent, Is.GreaterThan(40));
                Assert.That(session.Lane(soaked, session.Ids.Wet), Is.Positive);
                Assert.That(session.AdmitRefusals, Is.Zero);
                uint before = session.Frame;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.That(stage.Session.Frame, Is.GreaterThan(before));
                yield return null;
                var block = new MaterialPropertyBlock();
                stage.HeatOverlay.GetPropertyBlock(block);
                Assert.That(block.GetTexture("_BaseMap"), Is.Not.Null);
            }
            finally
            {
                root.SetActive(false);
                Object.Destroy(root);
                Object.Destroy(presentation);
                Object.Destroy(world);
                Object.Destroy(tuning);
                Object.Destroy(materials);
            }
        }
    }
}
#endif
