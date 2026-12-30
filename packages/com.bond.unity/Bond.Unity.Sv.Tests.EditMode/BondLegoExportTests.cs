using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Bond.Author;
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
        [TestCase((ushort)0)]
        [TestCase((ushort)1)]
        [TestCase((ushort)32766)]
        public void AmbiguousMotionAndTimelineNamesNeverRoundTripAsTheOtherClip(ushort clip)
        {
            string name = BondSceneRuleNames.MotionName(clip);
            uint motionId = BondPorts.SaClipEdge(clip);
            uint timelineId = BondSceneClips.FirstId;
            var control = new BondSceneRuleNames(new[] { "Retreat" });
            var collision = new BondSceneRuleNames(new[] { name });
            byte[] token = Encoding.UTF8.GetBytes(name);
            string trigger = "WHEN clip " + name + " starts THEN boost_power 20 for 60 frames";
            Assert.That(RuleText.Parse(Encoding.UTF8.GetBytes(trigger), ref control, out ReactorDef motion).Ok, Is.True);
            Assert.That(motion.EdgeId, Is.EqualTo(motionId));
            Assert.That(collision.Find(NameKind.Clip, token, out uint wrong), Is.False);
            Assert.That(wrong, Is.Zero);
            byte[] buffer = new byte[1024];
            Assert.That(collision.NameOf(NameKind.Clip, motionId, buffer), Is.EqualTo(-1));
            Assert.That(collision.NameOf(NameKind.Clip, timelineId, buffer), Is.EqualTo(-1));
            Assert.That(RuleText.Write(ref motion, buffer, ref collision).Error, Is.EqualTo(TextError.UnknownName));
            Assert.That(RuleText.Parse(Encoding.UTF8.GetBytes(trigger), ref collision, out _).Error, Is.EqualTo(TextError.UnknownName));
            Assert.That(RuleText.Parse(Encoding.UTF8.GetBytes("WHEN clip \"" + name + "\" ends THEN boost_power 20 for 60 frames"), ref collision, out _).Error, Is.EqualTo(TextError.UnknownName));
            Assert.That(RuleWords.Parse("When the " + name + " clip starts, then boost_power 20 for 60 frames.", ref collision, out _).Error, Is.EqualTo(TextError.UnknownName));
            Assert.That(RuleText.Parse(Encoding.UTF8.GetBytes("WHEN input HitButton THEN play_tl " + name), ref collision, out _).Error, Is.EqualTo(TextError.UnknownName));

            // Directly selected numeric effects have a lossless textual spelling even when their name is ambiguous.
            string numeric = "WHEN input HitButton THEN play_tl " + timelineId;
            Assert.That(RuleText.Parse(Encoding.UTF8.GetBytes(numeric), ref collision, out ReactorDef selected).Ok, Is.True);
            Assert.That(selected.E0.Amount, Is.EqualTo((int)timelineId));
            TextResult written = RuleText.Write(ref selected, buffer, ref collision);
            Assert.That(written.Ok, Is.True);
            Assert.That(Encoding.UTF8.GetString(buffer, 0, written.Position), Is.EqualTo(numeric));
            Assert.That(RuleText.Parse(buffer.AsSpan(0, written.Position), ref collision, out ReactorDef read).Ok, Is.True);
            Assert.That(RuleForm.Hash(ref read), Is.EqualTo(RuleForm.Hash(ref selected)));
        }

        [TestCase("motion_01")]
        [TestCase("motion_+1")]
        [TestCase("motion_32767")]
        [TestCase("motion_32768")]
        [TestCase("Motion_1")]
        [TestCase("Retreat")]
        [TestCase("IntroClip")]
        public void UnambiguousSceneNamesStillResolveAndMotionSpellingsStayExact(string timeline)
        {
            var names = new BondSceneRuleNames(new[] { timeline });
            byte[] buffer = new byte[256];
            uint timelineId = BondSceneClips.FirstId;
            uint motionId = BondPorts.SaClipEdge(1);
            Assert.That(names.Find(NameKind.Clip, Encoding.UTF8.GetBytes(timeline), out uint found), Is.True);
            Assert.That(found, Is.EqualTo(timelineId));
            int length = names.NameOf(NameKind.Clip, timelineId, buffer);
            Assert.That(length, Is.GreaterThan(0));
            Assert.That(Encoding.UTF8.GetString(buffer, 0, length), Is.EqualTo(timeline));
            Assert.That(names.Find(NameKind.Clip, Encoding.UTF8.GetBytes("motion_1"), out found), Is.True);
            Assert.That(found, Is.EqualTo(motionId));
            length = names.NameOf(NameKind.Clip, motionId, buffer);
            Assert.That(Encoding.UTF8.GetString(buffer, 0, length), Is.EqualTo("motion_1"));
            Assert.That(names.Find(NameKind.Input, Encoding.UTF8.GetBytes("HitButton"), out found), Is.True);
            Assert.That(found, Is.Zero);
        }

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

        [TestCase("trailing comma")]
        [TestCase("line comment")]
        [TestCase("outer suffix")]
        [TestCase("unrelated name")]
        [TestCase("escaped existing name")]
        [TestCase("same existing name")]
        [TestCase("same batch name")]
        [TestCase("trailing root comment")]
        [TestCase("empty with comments")]
        [TestCase("rule key after nested metadata")]
        [TestCase("last root rules property")]
        [TestCase("last direct name property")]
        [TestCase("incoming line comment")]
        [TestCase("escaped last rules property")]
        [TestCase("last duplicate generated name")]
        [TestCase("last duplicate null name")]
        [TestCase("duplicate metadata")]
        [TestCase("closing CRLF and comment")]
        public void LiveArmedRowsAppendToTheSelectedRulesArray(string scenario)
        {
            var world = ScriptableObject.CreateInstance<BondSvLegoWorldSettings>();
            try
            {
                using var session = new BondSvLegoSession(world);
                Assert.AreEqual(Verdict.Accepted, session.ArmRule("WHEN input JumpButton IF Shield = 0 THEN heal 15").Verdict);
                session.Step();
                var first = session.ArmedRuleRows(null);
                Assert.AreEqual(1, first.Count);
                string row = first[0];
                Assert.AreEqual(Verdict.Accepted, session.ArmRule("WHEN input HitButton THEN heal 5").Verdict);
                session.Step();
                var all = session.ArmedRuleRows(null);
                Assert.AreEqual(2, all.Count);
                CollectionAssert.Contains(all, row);
                string previous = all[0] == row ? all[1] : all[0];
                Assert.AreNotEqual(row, previous);

                using var rowJson = JsonDocument.Parse(row);
                using var previousJson = JsonDocument.Parse(previous);
                string name = rowJson.RootElement.GetProperty("name").GetString();
                string previousName = previousJson.RootElement.GetProperty("name").GetString();
                StringAssert.StartsWith("armed_", name);
                Assert.AreNotEqual(name, previousName);
                Assert.AreEqual("HitButton", previousJson.RootElement.GetProperty("when").GetProperty("input").GetString());
                var (original, expectedAdded, expectedRows, incoming) = AppendCase(scenario, row, name, previous, previousName);
                var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

                using var oldJson = JsonDocument.Parse(original, options);
                Assert.AreEqual(expectedRows - expectedAdded, oldJson.RootElement.GetProperty("rules").GetArrayLength(),
                    "the legal input was already readable by the generator's JSON dialect");

                string grown = BondRuleExport.AppendRows(original, incoming, out int added);
                Assert.AreEqual(expectedAdded, added);
                using var newJson = JsonDocument.Parse(grown, options);
                var rules = newJson.RootElement.GetProperty("rules");
                Assert.AreEqual(expectedRows, rules.GetArrayLength());
                var last = rules[expectedRows - 1];
                Assert.AreEqual(name, last.GetProperty("name").GetString());
                Assert.AreEqual("JumpButton", last.GetProperty("when").GetProperty("input").GetString());
                var condition = last.GetProperty("if")[0];
                Assert.AreEqual("Shield", condition.GetProperty("lane").GetString());
                Assert.AreEqual("=", condition.GetProperty("cmp").GetString());
                Assert.AreEqual(0, condition.GetProperty("value").GetInt32());
                Assert.AreEqual("heal", last.GetProperty("then")[0].GetProperty("verb").GetString());
                Assert.AreEqual(15, last.GetProperty("then")[0].GetProperty("amount").GetInt32());

                int propertyCount = 0, lastRules = -1;
                foreach (var property in oldJson.RootElement.EnumerateObject())
                {
                    if (property.Name == "rules") lastRules = propertyCount;
                    propertyCount++;
                }
                var otherProperties = newJson.RootElement.EnumerateObject();
                int at = 0;
                foreach (var property in oldJson.RootElement.EnumerateObject())
                {
                    Assert.IsTrue(otherProperties.MoveNext());
                    var other = otherProperties.Current;
                    Assert.AreEqual(property.Name, other.Name);
                    if (at != lastRules) Assert.AreEqual(property.Value.GetRawText(), other.Value.GetRawText());
                    at++;
                }
                Assert.AreEqual(propertyCount, at);
                Assert.IsFalse(otherProperties.MoveNext());
                int preserved = 0;
                foreach (char c in grown)
                    if (preserved < original.Length && original[preserved] == c) preserved++;
                Assert.AreEqual(original.Length, preserved, "preserve source comments and formatting");
                if (scenario == "incoming line comment")
                    StringAssert.Contains("// incoming final comment", grown);
                if (expectedAdded == 0) Assert.AreEqual(original, grown);
                Assert.AreEqual(grown, BondRuleExport.AppendRows(grown, incoming, out int repeated));
                Assert.AreEqual(0, repeated);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(world);
            }
        }

        static (string Original, int Added, int Count, string[] Rows) AppendCase(
            string scenario, string row, string name, string previous, string previousName)
        {
            string[] one = { row };
            string rowStart = "{\"name\":\"" + name + "\"";
            string previousStart = "{\"name\":\"" + previousName + "\"";
            switch (scenario)
            {
                case "trailing comma": return ("{\"rules\":[" + previous + ",]}", 1, 2, one);
                case "line comment": return ("{\"rules\":[" + previous + " // existing final row ]\n]}", 1, 2, one);
                case "outer suffix": return ("{\"rules\":[" + previous + "],\"metadata\":[\"metadata ]\"]}", 1, 2, one);
                case "unrelated name": return ("{\"metadata\":[\"" + name + "\"],\"rules\":[" + previous + "]}", 1, 2, one);
                case "escaped existing name":
                    return ("{\"rules\":[" + row.Replace("\"" + name + "\"", "\"\\u0061" + name.Substring(1) + "\"") + "]}", 0, 1, one);
                case "same existing name": return ("{\"rules\":[" + row + "]}", 0, 1, one);
                case "same batch name": return ("{\"rules\":[]}", 1, 1, new[] { row, row });
                case "trailing root comment": return ("{\"rules\":[" + previous + "]} // ignored ]", 1, 2, one);
                case "empty with comments": return ("{\"rules\":[ /* empty */ ]}", 1, 1, one);
                case "rule key after nested metadata": return ("{\"metadata\":{\"rules\":[0]},\"rules\":[]}", 1, 1, one);
                case "last root rules property": return ("{\"rules\":[0],\"rules\":[]}", 1, 1, one);
                case "last direct name property":
                    return ("{\"rules\":[" + previous.Replace(previousStart, "{\"name\":\"" + name + "\",\"name\":\"" + previousName + "\"") + "]}", 1, 2, one);
                case "incoming line comment":
                    return ("{\"rules\":[]}", 2, 2, new[] { previous + " // incoming final comment", row });
                case "escaped last rules property":
                    return ("{\"rules\":[" + row + "],\"r\\u0075les\":[]}", 1, 1, one);
                case "last duplicate generated name":
                    return ("{\"rules\":[" + row.Replace(rowStart, "{\"name\":\"old\",\"name\":\"" + name + "\"") + "]}", 0, 1, one);
                case "last duplicate null name":
                    return ("{\"rules\":[" + previous.Replace(previousStart, "{\"name\":\"" + name + "\",\"name\":null") + "]}", 1, 2, one);
                case "duplicate metadata": return ("{\"metadata\":[1],\"rules\":[],\"metadata\":[2]}", 1, 1, one);
                case "closing CRLF and comment":
                    return ("{\r\n\t\"rules\":[\r\n\t\t" + previous + " // preserve the comment\r\n\t]\r\n}\r\n", 1, 2, one);
                default: throw new ArgumentException("Unknown append case " + scenario);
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
