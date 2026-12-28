using System;
using System.IO;
using System.Text.Json;
using Bond.Unity.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Bond.Unity.Tests.EditMode
{
    public sealed class BondSettingsExportTests
    {
        [Test]
        public void SelectedConfigWritesOnceAndRejectsInvalidNumbersBeforePublishing()
        {
            var previous = Selection.objects;
            var config = BondPlaygroundConfig.CreateRuntimeDefault();
            string directory = Directory.CreateTempSubdirectory("bond-").FullName;
            try
            {
                var settings = config.Settings;
                settings.UnitCount = 19;
                config.Settings = settings;
                Selection.activeObject = config;
                Assert.IsTrue(BondSettingsExport.CanExport);
                BondSettingsExport.Write(directory);
                string path = Path.Combine(directory, "playground.json");
                string text = File.ReadAllText(path);
                Assert.AreEqual(BondSettingsExport.Playground(config), text);
                using var json = JsonDocument.Parse(text);
                Assert.AreEqual(19, json.RootElement.GetProperty("settings").GetProperty("unitCount").GetInt32());
                Assert.AreEqual(config.Verbs.HitDefault, json.RootElement.GetProperty("verbs").GetProperty("hitDefault").GetInt32());
                Assert.Throws<IOException>(() => BondSettingsExport.Write(directory));
                Assert.Throws<IOException>(() => BondSettingsExport.Save(path, "{}"));
                Assert.AreEqual(text, File.ReadAllText(path));
                File.Delete(path);
                BondSettingsExport.Save("", text);
                Assert.Throws<System.Text.EncoderFallbackException>(() => BondSettingsExport.Save(path, "\ud800"));
                settings.FixedDeltaTime = float.NaN;
                config.Settings = settings;
                Assert.Throws<ArgumentException>(() => BondSettingsExport.Write(directory));
                Assert.IsEmpty(Directory.GetFileSystemEntries(directory));
                Selection.objects = Array.Empty<UnityEngine.Object>();
                Assert.IsFalse(BondSettingsExport.CanExport);
                Assert.Throws<ArgumentException>(() => BondSettingsExport.Write(directory));
            }
            finally
            {
                Selection.objects = previous;
                UnityEngine.Object.DestroyImmediate(config);
                Directory.Delete(directory, true);
            }
        }
    }
}
