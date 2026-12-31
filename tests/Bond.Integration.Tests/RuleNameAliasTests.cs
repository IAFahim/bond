using System;
using System.IO;
using System.Text;
using Bond;
using Bond.Gen;
using Bond.Lego;
using Xunit;

namespace Bond.Integration.Tests
{
    public unsafe class RuleNameAliasTests
    {
        static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value);

        static LiveBondTables Lego()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            cfg.Namespace = "Bond.Lego";
            return LiveTables.Build(plan, cfg);
        }

        static PackRuleNames Names(LiveBondTables tables) =>
            new PackRuleNames(tables.Plan.Schema, tables.Config, tables.Output.VerbIndexByName);

        [Fact]
        public void CommittedGeneratedNamesMatchTheOfficialLegoNamespace()
        {
            using var tables = Lego();
            string path = Path.Combine(TestArenaHelper.BondRoot(), "packages", "com.bond.unity",
                "Bond.Unity.SvLego", "Generated", "Bond", "GeneratedRuleNames.g.cs");
            Assert.Equal(File.ReadAllText(path), tables.Output.GeneratedRuleNamesCode);
        }

        [Theory]
        [InlineData(NameKind.Lane, "hp", "Health", 8u)]
        [InlineData(NameKind.Verb, "strike", "hit", 0u)]
        public void RealWordsUseTheSameNamedIdsInGeneratedAndPortableAuthoring(NameKind kind, string alias,
            string primary, uint expected)
        {
            using var tables = Lego();
            var live = Names(tables);
            var generated = default(GeneratedRuleNames);
            Assert.True(generated.Find(kind, Bytes(primary), out uint generatedPrimary));
            Assert.Equal(expected, generatedPrimary);
            Assert.True(live.Find(kind, Bytes(primary), out uint livePrimary));
            Assert.Equal(expected, livePrimary);
            Assert.True(generated.Find(kind, Bytes(alias), out uint generatedAlias));
            Assert.Equal(expected, generatedAlias);
            Assert.True(live.Find(kind, Bytes(alias), out uint liveAlias));
            Assert.Equal(expected, liveAlias);
        }

        [Theory]
        [InlineData(NameKind.Lane, "Health", 8u)]
        [InlineData(NameKind.Verb, "hit", 0u)]
        public void ReadBackKeepsThePrimaryName(NameKind kind, string primary, uint id)
        {
            using var tables = Lego();
            var live = Names(tables);
            var generated = default(GeneratedRuleNames);
            Span<byte> bytes = stackalloc byte[256];
            int n = generated.NameOf(kind, id, bytes);
            Assert.True(n > 0);
            Assert.Equal(primary, Encoding.UTF8.GetString(bytes.Slice(0, n)));
            n = live.NameOf(kind, id, bytes);
            Assert.True(n > 0);
            Assert.Equal(primary, Encoding.UTF8.GetString(bytes.Slice(0, n)));
        }

        [Theory]
        [InlineData(NameKind.Verb, "hp")]
        [InlineData(NameKind.Lane, "strike")]
        [InlineData(NameKind.Lane, "HP")]
        [InlineData(NameKind.Verb, "Strike")]
        [InlineData(NameKind.Lane, "not_a_pack_lane")]
        [InlineData(NameKind.Verb, "not_a_pack_verb")]
        [InlineData(NameKind.Lane, "")]
        public void UnknownAndWrongKindNamesRemainUnknown(NameKind kind, string text)
        {
            using var tables = Lego();
            var live = Names(tables);
            var generated = default(GeneratedRuleNames);
            Assert.False(generated.Find(kind, Bytes(text), out uint generatedId));
            Assert.Equal(0u, generatedId);
            Assert.False(live.Find(kind, Bytes(text), out uint liveId));
            Assert.Equal(0u, liveId);
        }

        [Theory]
        [InlineData("Health")]
        [InlineData("MaxHealth")]
        public void RepeatedAliasStillDoesNotGuess(string secondTarget)
        {
            using var tables = Lego();
            tables.Config.Aliases.Add(new AliasSpec(NameKind.Lane, "hp", secondTarget));
            var live = Names(tables);
            Assert.False(live.Find(NameKind.Lane, Bytes("hp"), out uint id));
            Assert.Equal(0u, id);
        }

        [Fact]
        public void PrimaryPrecedenceAndNonrecursiveAliasFailureRemain()
        {
            using var tables = Lego();
            tables.Config.Aliases.Add(new AliasSpec(NameKind.Lane, "Health", "MaxHealth"));
            tables.Config.Aliases.Add(new AliasSpec(NameKind.Lane, "health_chain", "hp"));
            tables.Config.Aliases.Add(new AliasSpec(NameKind.Lane, "missing_lane_alias", "not_a_pack_lane"));
            var live = Names(tables);
            Assert.True(live.Find(NameKind.Lane, Bytes("Health"), out uint id));
            Assert.Equal(8u, id);
            Assert.False(live.Find(NameKind.Lane, Bytes("health_chain"), out id));
            Assert.Equal(0u, id);
            Assert.False(live.Find(NameKind.Lane, Bytes("missing_lane_alias"), out id));
            Assert.Equal(0u, id);
        }

        [Fact]
        public void PortableAliasTextHasTheSameCanonicalRuleAsGeneratedText()
        {
            using var tables = Lego();
            var live = Names(tables);
            var generated = default(GeneratedRuleNames);
            const string exact = "WHEN event LowHealth starts IF Health < 20 THEN heal 5";
            const string alias = "WHEN event LowHealth starts IF hp < 20 THEN heal 5";
            Assert.True(RuleText.Parse(Bytes(exact), ref live, out var canonical).Ok);
            Assert.True(RuleText.Parse(Bytes(exact), ref generated, out var canonicalGenerated).Ok);
            Assert.True(RuleForm.Same(ref canonical, ref canonicalGenerated));
            Assert.True(RuleText.Parse(Bytes(alias), ref generated, out var generatedAlias).Ok);
            Assert.True(RuleForm.Same(ref canonical, ref generatedAlias));
            TextResult parsed = RuleText.Parse(Bytes(alias), ref live, out var liveAlias);
            Assert.True(parsed.Ok, parsed.Error + " at " + parsed.Position);
            Assert.True(RuleForm.Same(ref canonical, ref liveAlias));
            Assert.Equal(RuleForm.Hash(ref canonical), RuleForm.Hash(ref liveAlias));
        }
    }
}
