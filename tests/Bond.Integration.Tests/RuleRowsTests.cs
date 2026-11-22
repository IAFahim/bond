using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;
using Bond.Gen;
using Xunit;
using Xunit.Abstractions;

namespace Bond.Integration.Tests
{
    /// <summary>
    /// Rules kept in the pack as rows, and the friendlier wording (issue #10), on the real Lego pack's names.
    /// A row, its exact text and its words are three spellings of one rule: same RuleForm.Hash, same armed reactor.
    /// </summary>
    public unsafe class RuleRowsTests
    {
        readonly ITestOutputHelper output;
        public RuleRowsTests(ITestOutputHelper output) { this.output = output; }

        [Fact]
        public void RowsArmTheSameReactorAsTheTextAndRoundTrip()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var names = new global::Bond.Gen.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            var tables = live.Tables;
            List<BondRuleRows.Loaded> rows = BondRuleRows.Load(TestArenaHelper.BuildLegoRulesJson(), ref names, ref tables);

            ushort arm = (ushort)live.VerbIndex("arm_reactor");
            Assert.Equal(RuleScenarioRunnerTests.Rules.Length, rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                Assert.True(rows[i].Ok, rows[i].Name + ": " + rows[i].Reason + " " + rows[i].Error);
                ReactorDef fromRow = rows[i].Rule.On;
                Assert.True(RuleText.Parse(Encoding.UTF8.GetBytes(RuleScenarioRunnerTests.Rules[i]), ref names, out ReactorDef fromText).Ok);

                // The text arms a reactor; the row finds that very reactor, because it is the same definition.
                // A fresh Bond per rule: two of the presets are the loop trap and would refuse each other.
                var bond = BondLoop.Create(BondConfig.Default, live.Tables);
                try
                {
                    int textId = ArmOk(bond, arm, ref fromText);
                    Assert.Equal(textId, RuleForm.Find(bond.Reactors, ref fromRow));
                }
                finally
                {
                    bond.Dispose();
                }
                Assert.Equal(RuleForm.Hash(ref fromText), rows[i].Rule.Hash);

                // Row -> definition -> row is stable, and the written row loads to the same rule.
                string written = BondRuleRows.Write(rows[i].Name, ref fromRow, ref names);
                output.WriteLine(written);
                List<BondRuleRows.Loaded> again = BondRuleRows.Load("{ \"rules\": [ " + written + " ] }", ref names, ref tables);
                Assert.True(again[0].Ok, again[0].Error);
                Assert.Equal(rows[i].Rule.Hash, again[0].Rule.Hash);
                ReactorDef back = again[0].Rule.On;
                Assert.Equal(written, BondRuleRows.Write(rows[i].Name, ref back, ref names));

                // The words say the same rule.
                Assert.True(RuleWords.Write(ref fromRow, ref names, out string words).Ok);
                output.WriteLine("  " + words);
                Assert.True(RuleWords.Parse(words, ref names, out ReactorDef fromWords).Ok, words);
                Assert.Equal(rows[i].Rule.Hash, RuleForm.Hash(ref fromWords));
            }

            // The README example in words, typed by a person.
            TextResult said = RuleWords.Parse("When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames.", ref names, out ReactorDef typed);
            Assert.True(said.Ok, said.Error + " at " + said.Position);
            Assert.Equal(rows[4].Rule.Hash, RuleForm.Hash(ref typed));
        }

        [Fact]
        public void RowsSayWhatIsWrongAndKeepTheRest()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var names = new global::Bond.Gen.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            var tables = live.Tables;
            const string json = """
            {
              "rules": [
                { "name": "fine", "when": { "input": "HitButton" }, "then": [ { "verb": "boost_power", "amount": 5, "frames": 10 } ] },
                { "name": "no_such_input", "when": { "input": "Nope" }, "then": [ { "verb": "boost_power" } ] },
                { "name": "input_with_edge", "when": { "input": "HitButton", "edge": "ends" }, "then": [ { "verb": "boost_power" } ] },
                { "name": "no_such_lane", "when": { "input": "HitButton" }, "if": [ { "lane": "Mana", "cmp": "<", "value": 3 } ], "then": [ { "verb": "boost_power" } ] },
                { "name": "bad_cmp", "when": { "input": "HitButton" }, "if": [ { "lane": "Health", "cmp": "<<", "value": 3 } ], "then": [ { "verb": "boost_power" } ] },
                { "name": "no_effect", "when": { "input": "HitButton" } },
                { "name": "never", "when": { "input": "HitButton" }, "if": [ { "lane": "Health", "cmp": "<", "value": 5 }, { "lane": "Health", "cmp": ">", "value": 7 } ], "then": [ { "verb": "boost_power" } ] },
                { "name": "while_stunned", "when": { "event": "Stunned" }, "then": [ { "verb": "boost_power", "amount": 10 } ], "hold": "while" },
              ]
            }
            """;
            List<BondRuleRows.Loaded> rows = BondRuleRows.Load(json, ref names, ref tables);
            foreach (var r in rows) output.WriteLine(r.Name + ": " + r.Reason + (r.Error != null ? " (" + r.Error + ")" : ""));
            Assert.Equal(8, rows.Count);
            Assert.True(rows[0].Ok);
            Assert.Equal("the pack has no input named \"Nope\"", rows[1].Error);
            Assert.Equal("an input has no edge", rows[2].Error);
            Assert.Equal("the pack has no lane named \"Mana\"", rows[3].Error);
            Assert.Equal(RuleReason.BadCondition, rows[4].Reason);
            Assert.Equal(RuleReason.NoEffect, rows[5].Reason);
            Assert.Equal(RuleReason.NeverTrue, rows[6].Reason);
            // "while" is two reactors: the grant when Stunned starts, its revoke when Stunned ends.
            Assert.True(rows[7].Ok, rows[7].Reason + " " + rows[7].Error);
            Assert.Equal(2, rows[7].Rule.Count);
            Assert.Equal(EdgeKind.EventEnter, rows[7].Rule.On.Edge);
            Assert.Equal(EdgeKind.EventLeave, rows[7].Rule.Off.Edge);
        }

        static int ArmOk(BondLoop bond, ushort armVerb, ref ReactorDef def)
        {
            int id = bond.DefineReactor(ref def);
            Assert.True(id >= 0, "DefineReactor refused the rule");
            var ctx = BondContext.Empty(0);
            var cmd = new BondCommand { Verb = armVerb, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)id };
            Assert.Equal(Verdict.Accepted, bond.Admit(ref cmd, ref ctx, 0, 10000, 0).Verdict);
            return id;
        }
    }
}
