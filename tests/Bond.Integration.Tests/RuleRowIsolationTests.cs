using System;
using System.Text.Json;
using Bond.Gen;
using Xunit;

namespace Bond.Integration.Tests
{
    public class RuleRowIsolationTests
    {
        [Theory]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("17")]
        [InlineData("true")]
        [InlineData("\"note\"")]
        public void NonObjectRowKeepsBothNeighboringAuthoredRulesAndItsDiagnostic(string row)
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = LiveTables.Build(plan, cfg);
            var names = new PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            var tables = live.Tables;
            using var authored = JsonDocument.Parse(TestArenaHelper.BuildLegoRulesJson());
            var source = authored.RootElement.GetProperty("rules");
            string first = source[0].GetRawText();
            string second = source[4].GetRawText();
            var control = BondRuleRows.Load("{\"rules\":[" + first + "," + second + "]}", ref names, ref tables);
            Assert.Equal(2, control.Count);
            Assert.All(control, item => Assert.True(item.Ok, item.Error));
            Assert.NotEqual(control[0].Rule.Hash, control[1].Rule.Hash);

            var loaded = BondRuleRows.Load("{\"rules\":[" + first + "," + row + "," + second + "]}", ref names, ref tables);
            Assert.Equal(3, loaded.Count);
            Assert.Equal(0, loaded[0].Index);
            Assert.True(loaded[0].Ok);
            Assert.Equal(control[0].Rule.Hash, loaded[0].Rule.Hash);
            Assert.Equal(1, loaded[1].Index);
            Assert.False(loaded[1].Ok);
            Assert.StartsWith("row 1 is not well formed:", loaded[1].Error);
            Assert.Equal(2, loaded[2].Index);
            Assert.True(loaded[2].Ok);
            Assert.Equal(control[1].Rule.Hash, loaded[2].Rule.Hash);
            Assert.Null(BondRulesEmitter.Emit("Fixture", loaded, ref names, out var errors));
            string error = Assert.Single(errors);
            Assert.StartsWith(BondRuleRows.FileName + ": row 1:", error);
            Assert.Contains("row 1 is not well formed:", error);
        }

        [Fact]
        public void TopLevelRulesStillRequireAnArray()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = LiveTables.Build(plan, cfg);
            var names = new PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            var tables = live.Tables;
            Assert.Empty(BondRuleRows.Load("{\"rules\":[]}", ref names, ref tables));
            Assert.Throws<FormatException>(() => BondRuleRows.Load("{\"rules\":{}}", ref names, ref tables));
        }
    }
}
