using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Bond.Author;
using Bond.Lego;
using Bond.Unity.Editor;
using UnityEditor;
using UnityEngine;

namespace Bond.Unity.SvLego.Editor
{
    public static class BondLegoExport
    {
        public static bool CanExport => BondSettingsExport.Selected<BondSvLegoWorldSettings>() != null;

        public static void Write(string directory) => BondSettingsExport.Publish(directory, "lego-world.json",
            World(BondSettingsExport.Selected<BondSvLegoWorldSettings>()));

        [MenuItem("CONTEXT/BondSvLegoWorldSettings/Export Bond JSON...")]
        static void Export(MenuCommand command)
        {
            var world = (BondSvLegoWorldSettings)command.context;
            BondSettingsExport.ChooseFile(world.name, () => World(world));
        }

        public static string World(BondSvLegoWorldSettings world)
        {
            if (world == null || world.Cast == null || world.Cast.Count == 0)
                throw new ArgumentException("Add a cast member.");
            if (world.HistoryFrames < BondSvLegoWorldSettings.MinHistoryFrames ||
                world.HistoryFrames > BondSvLegoWorldSettings.MaxHistoryFrames || world.RewindButtonFrames < 1 ||
                world.StepsPerSecond < 1 || world.FastestStepsPerSecond > 240 ||
                world.Issuer < 0 || world.Issuer > 3 || world.ConfidenceBp < 0 || world.ConfidenceBp > 10000)
                throw new ArgumentException("Check history, rewind, step rates, issuer and confidence in World Settings.");
            var problems = world.Problems();
            if (problems.Count > 0) throw new ArgumentException(string.Join("\n", problems));
            var namesInUse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in world.Cast)
            {
                if (!Enum.IsDefined(typeof(LegoPackSv.Template), member.Template))
                    throw new ArgumentException("Unknown Lego template on " + member.Name);
                if (string.IsNullOrWhiteSpace(member.ShownName) || !namesInUse.Add(member.ShownName))
                    throw new ArgumentException("Give each cast member a unique displayed name: " + member.ShownName);
            }

            string text = (world.StarterRule ?? "").Trim();
            if (text.Length > 0)
            {
                GeneratedRuleNames names = default;
                var result = RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out ReactorDef rule);
                if (!result.Ok && !text.StartsWith("WHEN ", StringComparison.Ordinal))
                    result = RuleWords.Parse(text, ref names, out rule);
                if (!result.Ok)
                    throw new ArgumentException($"Starter Rule needs pack names. {result.Error} at {result.Position}.");
                if (rule.Class == ClassKind.Unit)
                    throw new ArgumentException("Use a template instead of a session unit number in Starter Rule.");
                using var pack = new BondGeneratedTables();
                for (int i = 0; i < rule.EffectCount; i++)
                {
                    var effect = i == 0 ? rule.E0 : i == 1 ? rule.E1 : i == 2 ? rule.E2 : rule.E3;
                    Reason problem = BondLoop.CheckEffect(ref pack.Tables, ref effect);
                    if (problem != Reason.None)
                        throw new ArgumentException($"Check Starter Rule effect {i + 1} against the Lego pack: {problem}.");
                }
            }

            return BondSettingsExport.Json(new
            {
                version = 1, pack = "lego",
                cast = world.Cast.Select(member => new { name = member.Name ?? "", template = member.Template.ToString() }),
                world.StepsPerSecond, world.FastestStepsPerSecond, world.StartPaused,
                world.HistoryFrames, world.RewindButtonFrames, world.Issuer, world.ConfidenceBp,
                StarterRule = world.StarterRule ?? "",
                PhysicsStage = Stage(world)
            });
        }

        static object Stage(BondSvLegoWorldSettings world)
        {
            if (world.PhysicsStage == null)
            {
                using var serialized = new SerializedObject(world);
                if (serialized.FindProperty(nameof(world.PhysicsStage)).objectReferenceEntityIdValue != default)
                    throw new ArgumentException("Repair the missing Physics Stage reference.");
                return null;
            }
            var bindings = TypeCache.GetTypesDerivedFrom<ILegoStageBinding>().Where(type => !type.IsAbstract).ToArray();
            if (bindings.Length == 0)
                throw new ArgumentException("Install the optional physics package or clear Physics Stage.");
            if (bindings.Length != 1)
                throw new ArgumentException("Keep only one Lego physics stage binding installed.");
            var binding = (ILegoStageBinding)Activator.CreateInstance(bindings[0]);
            return binding.Read(world.PhysicsStage);
        }
    }

    public interface ILegoStageBinding
    {
        object Read(ScriptableObject settings);
    }

    public static class BondArmedExport
    {
        static BondSvLegoPlayground Selected => BondSettingsExport.SelectedComponent<BondSvLegoPlayground>();

        public static bool CanExport => Selected != null && Selected.Session != null;

        public static void Write(string directory) =>
            BondSettingsExport.Publish(directory, "rules.bond.json", Armed(Selected?.Session));

        [MenuItem("CONTEXT/BondSvLegoPlayground/Export armed rules JSON...")]
        static void Export(MenuCommand command)
        {
            var playground = (BondSvLegoPlayground)command.context;
            BondSettingsExport.ChooseFile("rules.bond", () => Armed(playground.Session));
        }

        public static string Armed(BondSvLegoSession session)
        {
            if (session == null) throw new ArgumentException("Run the Lego playground and arm a rule first.");
            var skipped = new List<string>();
            var rows = session.ArmedRuleRows(skipped);
            if (skipped.Count > 0)
                throw new ArgumentException("Export only custom rules with pack names. Revoke these first: " + string.Join("; ", skipped));
            if (rows.Count == 0) throw new ArgumentException("Arm a custom rule first.");
            if (new HashSet<string>(rows, StringComparer.Ordinal).Count != rows.Count)
                throw new ArgumentException("Revoke duplicate rules before exporting.");
            string file = BondRuleExport.AppendRows("{\"rules\":[]}", rows, out _);
            using var document = JsonDocument.Parse(file);
            foreach (var row in document.RootElement.GetProperty("rules").EnumerateArray())
                if (row.TryGetProperty("for", out var scope) && scope.TryGetProperty("unit", out _))
                    throw new ArgumentException("Revoke unit-specific rules and use a template instead of a session unit number.");
            return file;
        }
    }
}
