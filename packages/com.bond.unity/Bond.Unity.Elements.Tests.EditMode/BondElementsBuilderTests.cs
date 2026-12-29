using System.IO;
using Bond.Elements;
using Bond.Unity.Elements.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Bond.Unity.Elements.Tests
{
    public sealed class BondElementsBuilderTests
    {
        bool made;

        [SetUp]
        public void SetUp()
        {
            if (AssetDatabase.IsValidFolder(BondElementsPlaygroundBuilder.Folder))
                Assert.Ignore(BondElementsPlaygroundBuilder.Folder + " already exists; this test only runs in a project without it.");
            made = true;
        }

        [TearDown]
        public void TearDown()
        {
            if (!made) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(BondElementsPlaygroundBuilder.Folder);
            made = false;
        }

        static BondElementsStage StageIn(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var stage = root.GetComponent<BondElementsStage>();
                if (stage != null) return stage;
            }

            return null;
        }

        [Test]
        public void TheMenuBuildsAPlayableSceneAndKeepsDesignerEditsOnRebuild()
        {
            Scene scene = BondElementsPlaygroundBuilder.Build();
            Assert.That(scene.IsValid(), Is.True);
            Assert.That(scene.path, Is.EqualTo(BondElementsPlaygroundBuilder.ScenePath));
            Assert.That(File.Exists(BondElementsPlaygroundBuilder.ScenePath), Is.True);

            BondElementsStage stage = StageIn(scene);
            Assert.That(stage, Is.Not.Null);
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(BondElementsPlaygroundBuilder.DataFolder + "scene.json");
            Assert.That(stage.Things.Count, Is.EqualTo(ElementsJson.Scene(json.text).Things.Count));
            Assert.That(stage.Law, Is.Not.Null);
            Assert.That(stage.HeatOverlay, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(stage.Materials), Is.EqualTo(BondElementsPlaygroundBuilder.MaterialsPath));
            Assert.That(AssetDatabase.GetAssetPath(stage.Tuning), Is.EqualTo(BondElementsPlaygroundBuilder.TuningPath));
            Assert.That(AssetDatabase.GetAssetPath(stage.World), Is.EqualTo(BondElementsPlaygroundBuilder.WorldPath));
            Assert.That(AssetDatabase.GetAssetPath(stage.Presentation), Is.EqualTo(BondElementsPlaygroundBuilder.PresentationPath));
            foreach (BondElementsThing thing in stage.Things)
            {
                Assert.That(thing, Is.Not.Null);
                Assert.That(thing.Body, Is.Not.Null, thing.SceneId);
            }

            int edited = stage.Materials.Rows[0].IgniteAt + 7;
            stage.Materials.Rows[0].IgniteAt = edited;
            EditorUtility.SetDirty(stage.Materials);
            AssetDatabase.SaveAssets();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.That(AssetDatabase.DeleteAsset(BondElementsPlaygroundBuilder.ScenePath), Is.True);

            Scene rebuilt = BondElementsPlaygroundBuilder.Build();
            BondElementsStage again = StageIn(rebuilt);
            Assert.That(again, Is.Not.Null);
            Assert.That(again.Materials.Rows[0].IgniteAt, Is.EqualTo(edited));
            Assert.That(AssetDatabase.LoadAssetAtPath<BondElementsMaterials>(BondElementsPlaygroundBuilder.MaterialsPath).Rows[0].IgniteAt, Is.EqualTo(edited));
        }
    }
}
