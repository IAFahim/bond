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
        const string Folder = "Packages/com.bond.unity/Bond.Unity.Elements/";
        const string DotNetDigestAt600 = "8fc2ff71579cbd77";

        GameObject root;
        BondElementsMaterials materials;
        BondElementsTuning tuning;
        BondElementsWorld world;
        BondElementsPresentation presentation;

        static TextAsset Read(string file)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + file);
            Assert.That(asset, Is.Not.Null, Folder + file);
            return asset;
        }

        BondElementsStage BuildStage(out ElementsScene layout)
        {
            root = new GameObject("Elements test");
            root.SetActive(false);
            materials = ScriptableObject.CreateInstance<BondElementsMaterials>();
            tuning = ScriptableObject.CreateInstance<BondElementsTuning>();
            world = ScriptableObject.CreateInstance<BondElementsWorld>();
            presentation = ScriptableObject.CreateInstance<BondElementsPresentation>();
            layout = ElementsJson.Scene(Read("Data/scene.json").text);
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
            Assert.That(stage.Session, Is.Not.Null);
            return stage;
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null)
            {
                root.SetActive(false);
                Object.Destroy(root);
            }

            if (presentation != null) Object.Destroy(presentation);
            if (world != null) Object.Destroy(world);
            if (tuning != null) Object.Destroy(tuning);
            if (materials != null) Object.Destroy(materials);
        }

        [UnityTest]
        public IEnumerator FireSpreadsAcrossTheFieldWhileTheSoakedCrateStaysWet()
        {
            BondElementsStage stage = BuildStage(out ElementsScene layout);
            ElementsSession session = stage.Session;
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

        [Test]
        public void TheSceneReachesTheDotNetDigestAndReplaysItAfterARewind()
        {
            ElementsSession session = BuildStage(out _).Session;
            session.Run(600);
            Assert.That(session.Digest().ToString("x16"), Is.EqualTo(DotNetDigestAt600));
            Assert.That(session.CanRewind(540), Is.True);
            session.RewindAndReplay(540);
            Assert.That(session.Frame, Is.EqualTo(600u));
            Assert.That(session.Digest().ToString("x16"), Is.EqualTo(DotNetDigestAt600));
        }
    }
}
#endif
