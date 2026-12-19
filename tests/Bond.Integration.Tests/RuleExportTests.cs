using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Gen;
using Bond.Lego;
using Bond.Unity.SvLego;
using Xunit;

namespace Bond.Integration.Tests
{
    public class RuleExportTests
    {
        static readonly string[] MoreRules =
        {
            "WHEN event LowHealth starts IF Health < 1/3 of MaxHealth AND in Stunned THEN heal 20",
            "WHEN event Stunned ends IF not in Dead THEN boost_power -5 for 30 frames ONCE",
            "WHEN clip IntroClip ends THEN play_tl LoopClip",
            "WHEN area FireZone entered THEN fire_hit 10",
            "WHEN event Stunned starts THEN boost_power 10 HELD",
        };

        [Fact]
        public void TheUnityRowWriterWritesWhatTheGeneratorReads()
        {
            var names = default(GeneratedRuleNames);
            var texts = new List<string>(BondGeneratedRules.Texts);
            texts.AddRange(MoreRules);
            var rows = new List<string>();
            for (int i = 0; i < texts.Count; i++)
            {
                TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes(texts[i]), ref names, out ReactorDef def);
                Assert.True(parsed.Ok, texts[i] + ": " + parsed.Error);
                Assert.True(BondRuleExport.TryWriteRow("exported_" + i, ref def, ref names, out string row, out string problem), problem);
                Assert.Equal(BondRuleRows.Write("exported_" + i, ref def, ref names), row);
                rows.Add(row);
            }

            string file = TestArenaHelper.BuildLegoRulesJson();
            string grown = BondRuleExport.AppendRows(file, rows, out int added);
            Assert.Equal(rows.Count, added);
            Assert.Equal(grown, BondRuleExport.AppendRows(grown, rows, out added));
            Assert.Equal(0, added);
            using var tables = new BondGeneratedTables();
            List<BondRuleRows.Loaded> before = BondRuleRows.Load(file, ref names, ref tables.Tables);
            List<BondRuleRows.Loaded> after = BondRuleRows.Load(grown, ref names, ref tables.Tables);
            Assert.Equal(before.Count + rows.Count, after.Count);
            Assert.All(after, loaded => Assert.True(loaded.Ok, loaded.Name + ": " + loaded.Error));
            Assert.Equal("exported_0", after[before.Count].Name);

            string empty = BondRuleExport.AppendRows("{\n  \"rules\": [ ]\n}\n", rows.GetRange(0, 1), out _);
            Assert.Single(BondRuleRows.Load(empty, ref names, ref tables.Tables));
        }
    }
}
