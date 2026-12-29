using System;
using System.IO;
using System.Text.Json;
using UnityEngine;
using UnityEditor;

namespace Bond.Unity.Editor
{
    public static class BondSettingsExport
    {
        [MenuItem("CONTEXT/BondPlaygroundConfig/Export Bond JSON...")]
        static void Export(MenuCommand command)
        {
            var config = (BondPlaygroundConfig)command.context;
            ChooseFile(config.name, () => Playground(config));
        }

        public static bool CanExport => Selected<BondPlaygroundConfig>() != null;

        public static void Write(string directory) =>
            Publish(directory, "playground.json", Playground(Selected<BondPlaygroundConfig>()));

        public static string Playground(BondPlaygroundConfig config)
        {
            if (config == null) throw new ArgumentException("Select a Bond Playground Config.");
            var s = config.Settings;
            var v = config.Verbs;
            if (!float.IsFinite(s.ArenaHalfExtent) || !float.IsFinite(s.FixedDeltaTime) || !float.IsFinite(s.SlowMoSpeedFactor))
                throw new ArgumentException("Use finite arena dimensions, frame time and slow motion speed.");
            Range("Unit count", 1, s.UnitCount, 256);
            Range("Initial HP", 1, s.InitialHp, s.MaxHp);
            Range("Low health threshold", 1, s.LowHealthThresholdPercent, 99);
            Range("Confidence", 0, s.DefaultConfidenceBp, 10000);
            Range("Depth cap", 1, s.DepthCap, 15);
            Range("Ring history", 64, s.RingHistoryFrames, 4096);
            if ((s.RingHistoryFrames & (s.RingHistoryFrames - 1)) != 0)
                throw new ArgumentException("Choose a power of two for Ring History Frames.");
            Range("Rewind", 1, s.DefaultRewindDeltaFrames, s.RingHistoryFrames / 2);
            if (s.ArenaHalfExtent <= 1 || s.FixedDeltaTime <= 0.001f || s.BaseMoveSpeed <= 0 || s.UnitSeed == 0 ||
                s.SlowMoSpeedFactor < 0.05f || s.SlowMoSpeedFactor > 2 || s.ReactorCapacity < 16 || s.LedgerCapacity < 64)
                throw new ArgumentException("Check arena size, frame time, speed, seed, slow motion (0.05 to 2) and reactor/ledger capacities (16/64 minimum).");
            if (v.VerbMaxFrames < 2 || v.VerbMaxTargets < 2 || v.InvisibleMaxFrames < 1)
                throw new ArgumentException("Set Verb Max Frames and Targets to at least 2 and Invisible Max Frames to at least 1.");
            Range("Slow motion frames", 1, s.SlowMoFrames, v.VerbMaxFrames);
            Range("Hit", v.HitMin, v.HitDefault, v.HitMax);
            Range("Heal", v.HealMin, v.HealDefault, v.HealMax);
            Range("Shield", v.ShieldMin, v.ShieldDefault, v.ShieldMax);
            Range("Thorns", v.ThornsMin, v.ThornsDefault, v.ThornsMax);
            Range("Speed", v.SpeedMin, v.SpeedDefault, v.SpeedMax);
            Range("Nuke", v.NukeMin, v.NukeDefault, v.NukeMax);
            var p = config.ToUnmanagedParams();
            Range("Shield frames", 1, v.ShieldDefaultFrames, p.VerbMaxFrames);
            Range("Thorns frames", 1, v.ThornsDefaultFrames, p.VerbMaxFrames);
            Range("Speed frames", 1, v.SpeedDefaultFrames, p.VerbMaxFrames);
            Range("Invisible frames", 1, v.InvisibleDefaultFrames, Math.Min(v.InvisibleMaxFrames, p.VerbMaxFrames));
            Range("SlowMo", v.SlowMoMin, p.SlowMoScaleBp, v.SlowMoMax);
            return Json(new { version = 1, settings = s, verbs = v });
        }

        static void Range(string verb, int min, int value, int max)
        {
            if (value < min || value > max)
                throw new ArgumentException($"{verb} value {value} must be between {min} and {max}.");
        }

        public static string Json(object data)
        {
            try
            {
                return JsonSerializer.Serialize(data, new JsonSerializerOptions
                {
                    IncludeFields = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    NewLine = "\n",
                    WriteIndented = true
                });
            }
            catch (ArgumentException error)
            {
                throw new ArgumentException("Use finite numbers for all settings, positions and colours. " + error.Message, error);
            }
        }

        public static T Selected<T>() where T : UnityEngine.Object =>
            Selection.count == 1 ? Selection.activeObject as T : null;

        public static T SelectedComponent<T>() where T : Component =>
            Selection.count == 1 && Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<T>() : null;

        public static void Publish(string directory, string fileName, string json)
        {
            if (string.IsNullOrEmpty(directory) || !Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
                throw new DirectoryNotFoundException("Choose an existing empty folder with an absolute path.");
            if (Directory.GetFileSystemEntries(directory).Length != 0)
                throw new IOException("Choose an empty folder for the export.");
            if (string.IsNullOrEmpty(fileName) || fileName != Path.GetFileName(fileName) || fileName.Contains('\\'))
                throw new ArgumentException("Use a plain JSON file name.");
            Save(Path.Combine(directory, fileName), json);
        }

        public static void ChooseFile(string name, Func<string> build)
        {
            var path = EditorUtility.SaveFilePanel("Export Bond JSON", "", name, "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                Save(path, build());
            }
            catch (Exception error)
            {
                EditorUtility.DisplayDialog("Bond export failed", error.Message, "OK");
            }
        }

        public static void Save(string path, string json)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a .json file.");
            if (File.Exists(path) || Directory.Exists(path))
                throw new IOException("Choose a new JSON file. The destination already exists.");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json, new System.Text.UTF8Encoding(false, true));
                File.Move(temp, path);
            }
            finally
            {
                File.Delete(temp);
            }
        }
    }
}
