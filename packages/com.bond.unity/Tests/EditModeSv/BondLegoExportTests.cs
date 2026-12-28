using System;
using System.IO;
using System.Text.Json;
using Bond.Lego;
using Bond.Unity.SvLego;
using Bond.Unity.SvLego.Editor;
using LegoPackSv;
using NUnit.Framework;
using UnityEngine;

namespace Bond.Unity.Sv.Tests
{
    public sealed class BondLegoExportTests
    {
        [TestCase("WHEN value Health drops THEN seek_tl IntroClip with 65535", true)]
        [TestCase("WHEN value Health drops THEN seek_tl IntroClip with 65536", false)]
        [TestCase("WHEN value Health drops THEN seek_tl IntroClip with 70000", false)]
        [TestCase("WHEN event LowHealth starts THEN heal 20 HELD", false)]
        [TestCase("WHEN event LowHealth starts THEN boost_power 20 for 30 frames HELD", false)]
        [TestCase("WHEN event LowHealth starts THEN boost_power 20 AND heal 20 HELD", false)]
        [TestCase("WHEN event LowHealth starts THEN boost_power 20 HELD", true)]
        public void StarterRuleMatchesTheSession(string rule, bool valid)
        {
            var world = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            try
            {
                using var session = new BondSvLegoSession(world);
                world.StarterRule = rule;
                Assert.AreEqual(valid, session.CheckRule(rule).Ok);
                if (!valid)
                {
                    Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
                    Assert.AreEqual(Verdict.Rejected, session.ArmRule(rule).Verdict);
                    return;
                }
                using var json = JsonDocument.Parse(BondLegoExport.World(world));
                string saved = json.RootElement.GetProperty("starterRule").GetString();
                Assert.AreEqual(rule, saved);
                Assert.AreEqual(Verdict.Accepted, session.ArmRule(saved).Verdict);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(world);
            }
        }

        [Test]
        public void WorldMatchesPortableInputInSpawnOrderAndRefusesBrokenReferences()
        {
            var world = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            try
            {
                Assert.That(BondLegoExport.World(world), Does.Contain(world.StarterRule));
                world.Cast.Clear();
                world.Cast.Add(new BondSvLegoCastMember { Name = "Scout", Template = Template.rifleman });
                world.Cast.Add(new BondSvLegoCastMember { Template = Template.dummy });
                world.StepsPerSecond = 30;
                world.FastestStepsPerSecond = 120;
                world.StartPaused = true;
                world.HistoryFrames = 96;
                world.RewindButtonFrames = 12;
                world.ConfidenceBp = 9700;
                world.StarterRule = BondGeneratedRules.Texts[0];
                string folder = global::UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BondSvLegoWorldSettings).Assembly).resolvedPath;
                string expected = File.ReadAllText(Path.Combine(folder, "Documentation~", "Exports", "lego-world.json"));
                Assert.AreEqual(expected.Replace("\r\n", "\n").TrimEnd(), BondLegoExport.World(world));
                world.Cast.Add(world.Cast[0]);
                Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
                world.Cast.RemoveAt(2);
                world.StarterRule = "WHEN input MissingButton THEN heal 5";
                Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
                world.StarterRule = BondGeneratedRules.Texts[0].Replace(" 35 ", " 999999 ");
                Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
                world.StarterRule = "WHEN input JumpButton FOR unit 7 THEN heal 15";
                Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
                world.StarterRule = "";
                world.PhysicsStage = world;
                Assert.Throws<ArgumentException>(() => BondLegoExport.World(world));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(world);
            }
        }

        [Test]
        public void ArmedRulesRequireACompletePortableSet()
        {
            var world = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            try
            {
                using var session = new BondSvLegoSession(world);
                Assert.Throws<ArgumentException>(() => BondArmedExport.Armed(session));
                Assert.AreEqual(Verdict.Accepted, session.ArmRule("WHEN input JumpButton IF Shield = 0 THEN heal 15").Verdict);
                session.Step();
                string text = BondArmedExport.Armed(session);
                using var json = JsonDocument.Parse(text);
                var rows = json.RootElement.GetProperty("rules");
                Assert.AreEqual(1, rows.GetArrayLength());
                Assert.AreEqual("heal", rows[0].GetProperty("then")[0].GetProperty("verb").GetString());
                Assert.AreEqual(text, BondArmedExport.Armed(session));
                Assert.AreEqual(Verdict.Accepted, session.ArmPackRule(0, out _).Verdict);
                session.Step();
                Assert.Throws<ArgumentException>(() => BondArmedExport.Armed(session));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(world);
            }
        }
    }
}
