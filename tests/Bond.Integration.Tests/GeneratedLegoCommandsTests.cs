using System;
using System.Globalization;
using System.IO;
using System.Text;
using Bond;
using Bond.Gen;
using Bond.Integration.Tests.Generated;
using Needle;
using Needle.Tools;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    /// <summary>
    /// The Lego pack's spoken commands as <c>Bond.Gen</c> emits them, checked in under <c>Generated/</c> so this project
    /// compiles them for real: Needle's generator reads the <c>[NeedleTools]</c> interface and makes the schema the model
    /// sees, and the generated sink is the code that turns a model call into a <c>BondCommand</c>.
    /// </summary>
    public class GeneratedLegoCommandsTests
    {
        static string GoldenPath() =>
            Path.Combine(TestArenaHelper.BondRoot(), "tests", "Bond.Integration.Tests", "Generated", "LegoSayCommands.g.cs");

        /// <summary>The checked-in file is what the emitter makes today. After changing <c>BondEmitter</c>, rewrite it with
        /// <c>BOND_REGEN=1 dotnet test tests/Bond.Integration.Tests --filter CheckedInLegoCommandsMatchTheEmitter</c>,
        /// then build again so the new file is compiled.</summary>
        [Fact]
        public void CheckedInLegoCommandsMatchTheEmitter()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            string emitted = BondEmitter.Emit(plan, cfg).SayCommandsCode.Replace("\r\n", "\n");
            if (Environment.GetEnvironmentVariable("BOND_REGEN") == "1")
                File.WriteAllText(GoldenPath(), emitted);
            Assert.Equal(emitted, File.ReadAllText(GoldenPath()).Replace("\r\n", "\n"));
        }

        [Fact]
        public void PackIdsMustFitAndBeOneToOne()
        {
            string speak = TestArenaHelper.BuildLegoSpeakJson();
            const string jump = "{ \"name\": \"JumpButton\", \"id\": 1 }";
            Assert.Contains(jump, speak);
            var tooBig = Assert.Throws<InvalidOperationException>(() => BondPackConfig.Parse(speak.Replace(jump, "{ \"name\": \"JumpButton\", \"id\": 70000 }")));
            Assert.Contains("70000", tooBig.Message);
            var shared = Assert.Throws<InvalidOperationException>(() => BondPackConfig.Parse(speak.Replace(jump, "{ \"name\": \"JumpButton\", \"id\": 0 }")));
            Assert.Contains("share id 0", shared.Message);
            const string words = "{ \"inputs\": [ { \"name\": \"JumpButton\", \"id\": 5 } ] }";
            var renamed = Assert.Throws<InvalidOperationException>(() => BondPackConfig.Parse(speak, words));
            Assert.Contains("named twice", renamed.Message);
            BondPackConfig.Parse(speak, "{ \"inputs\": [ { \"name\": \"JumpButton\", \"id\": 1 } ] }");
        }

        [Fact]
        public void PackTextCannotBreakTheGeneratedCode()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            string speak = TestArenaHelper.BuildLegoSpeakJson();
            const string hit = "\"description\": \"Deal physical damage\",";
            Assert.Contains(hit, speak);
            string odd = speak.Replace(hit, "\"description\": \"Deal\\u2028damage\", \"paramName\": \"frames\",");
            string code = BondEmitter.Emit(plan, BondPackConfig.Parse(odd)).SayCommandsCode;
            Assert.DoesNotContain("\u2028", code);
            Assert.Contains("Deal\\u2028damage", code);
            Assert.Contains("int framesArg", code);
            const string ns = "\"namespace\": \"Bond.Integration.Tests.Generated\"";
            Assert.Contains(ns, speak);
            Assert.Throws<InvalidOperationException>(() => BondPackConfig.Parse(speak.Replace(ns, "\"namespace\": \"Bond.Lego; class X\"")));
            Assert.Throws<InvalidOperationException>(() => BondPackConfig.Parse(speak.Replace("\"IBondGeneratedCommands\"", "\"I Say\"")));
        }

        [Fact]
        public void ABadlyFormedRuleRowFailsAloneAndTheOthersLoad()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var names = new global::Bond.Gen.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            const string good = "{ \"name\": \"good\", \"when\": { \"input\": \"HitButton\" }, \"then\": [ { \"verb\": \"heal\", \"amount\": 5 } ] }";
            const string bad = "{ \"name\": \"bad\", \"when\": { \"input\": \"HitButton\" }, \"for\": 3, \"then\": [ { \"verb\": \"heal\", \"amount\": 5 } ] }";
            var rows = BondRuleRows.Load("{ \"rules\": [ " + good + ", " + bad + ", " + good + " ] }", ref names, ref live.Tables);
            Assert.Equal(3, rows.Count);
            Assert.True(rows[0].Error == null && rows[0].Reason == RuleReason.None, rows[0].Error);
            Assert.NotNull(rows[1].Error);
            Assert.True(rows[2].Error == null && rows[2].Reason == RuleReason.None, rows[2].Error);
        }

        [Fact]
        public void AWindowsCheckoutHasTheSameConfigHash()
        {
            string speak = TestArenaHelper.BuildLegoSpeakJson();
            Assert.DoesNotContain("\r\n", speak);
            Assert.Equal(BondPackConfig.Parse(speak).ConfigHash, BondPackConfig.Parse(speak.Replace("\n", "\r\n")).ConfigHash);
        }

        [Fact]
        public void TheEmitterWritesTheSameCodeInEveryCulture()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            CultureInfo before = CultureInfo.CurrentCulture;
            CompiledBondOutput invariant, swedish;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                invariant = BondEmitter.Emit(plan, cfg);
                CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
                Assert.NotEqual("-50", (-50).ToString());
                swedish = BondEmitter.Emit(plan, cfg);
                Assert.Equal("sv-SE", CultureInfo.CurrentCulture.Name);
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
            Assert.Equal(invariant.SayCommandsCode, swedish.SayCommandsCode);
            Assert.Equal(invariant.GeneratedBondTablesCode, swedish.GeneratedBondTablesCode);
            Assert.Equal(invariant.GeneratedRuleNamesCode, swedish.GeneratedRuleNamesCode);
            Assert.Equal(invariant.BondHash, swedish.BondHash);
        }

        /// <summary>The generated sink, driven through Needle's generated bind and dispatch (issue #9). The four Lego verbs
        /// that take names have one tool with a free-text target: a keyword the verb allows picks its Who, anything else
        /// is looked up as a unit's name, and an empty target is no target. Warm dispatch allocates nothing.</summary>
        [Fact]
        public unsafe void GeneratedSinkMapsTargetKeywordsAndUnitNamesWithZeroWarmAlloc()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            var bond = BondLoop.Create(bondCfg, live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                int hero = loop.Spawn(0);
                int boss = loop.Spawn(0);
                int goblin = loop.Spawn(0);
                bond.Names.Add(Hash64.Name("Orc Boss"u8), (uint)boss);

                var sink = new BondSaySink
                {
                    Bond = bond,
                    Context = new BondContext { SubmitFrame = 0, Speaker = (uint)hero, Target = (uint)goblin, SetMask = BondIds.NoMask },
                    Issuer = 0,
                    ConfidenceBp = 10000,
                    Now = 0,
                };

                AdmitResult Say(string tool, string args)
                {
                    Assert.True(BondGeneratedCommands.TryBind(new FunctionCall(tool, args), out var cmd), tool + " " + args);
                    BondGeneratedCommands.Dispatch(ref sink, cmd);
                    sink.Now++;
                    sink.Context.SubmitFrame++;
                    return sink.LastResult;
                }

                // A keyword, in the spelling a model or a person uses: the verb's Who, not a unit called "my target".
                AdmitResult r = Say("hit", "{\"target\":\"my target\",\"amount\":35}");
                Assert.Equal(Verdict.Accepted, r.Verdict);
                Assert.Equal((uint)goblin, r.Target0);
                r = Say("heal", "{\"target\":\"ME\",\"amount\":5}");
                Assert.Equal(Verdict.Accepted, r.Verdict);
                Assert.Equal((uint)hero, r.Target0);

                // Anything else is a unit's name, looked up in the name table.
                r = Say("hit", "{\"target\":\"Orc Boss\",\"amount\":15}");
                Assert.Equal(Verdict.Accepted, r.Verdict);
                Assert.Equal((uint)boss, r.Target0);
                r = Say("fire_hit", "{\"target\":\"nobody here\"}");
                Assert.Equal(Verdict.Rejected, r.Verdict);
                Assert.Equal(Reason.NoTarget, r.Reason);

                // stun allows my_target and names only, so "me" is a name nobody has, never the speaker.
                r = Say("stun", "{\"target\":\"me\"}");
                Assert.Equal(Verdict.Rejected, r.Verdict);
                Assert.Equal(Reason.NoTarget, r.Reason);

                uint stunFrame = sink.Now;
                r = Say("stun", "{\"target\":\"my_target\",\"ticks\":50}");
                Assert.Equal(Verdict.Accepted, r.Verdict);
                BondOp stun = default;
                Assert.Equal(1, bond.CopyInputFrame(stunFrame, &stun, 1));
                Assert.Equal(OpKind.Send, stun.Kind);
                Assert.Equal((byte)Channel.StunTime, stun.RecordChannel);
                Assert.Equal(50, stun.Amount);

                // An empty target is no target at all.
                r = Say("hit", "{\"target\":\"\"}");
                Assert.Equal(Verdict.Rejected, r.Verdict);

                Assert.True(BondGeneratedCommands.TryBind(new FunctionCall("hit", "{\"target\":\"Orc Boss\",\"amount\":1}"), out var warmNamed));
                Assert.True(BondGeneratedCommands.TryBind(new FunctionCall("hit", "{\"target\":\"my_target\",\"amount\":1}"), out var warmKeyword));
                BondGeneratedCommands.Dispatch(ref sink, warmNamed);
                BondGeneratedCommands.Dispatch(ref sink, warmKeyword);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    sink.Now++;
                    sink.Context.SubmitFrame++;
                    BondGeneratedCommands.Dispatch(ref sink, (i & 1) == 0 ? warmNamed : warmKeyword);
                }
                Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            finally
            {
                bond.Dispose();
            }
        }

        /// <summary>Rule authoring has its own schema (issue #11). A player's session sees only the command tools, an
        /// authoring session only the rule tools, and neither binds the other's calls. A rule said through the rule
        /// tools builds the same definition as the preset's exact text, and confirming it arms it.</summary>
        [Fact]
        public unsafe void RuleToolsHaveTheirOwnSchemaAndBuildTheSameRuleAsTheText()
        {
            string schema = Encoding.UTF8.GetString(BondGeneratedCommands.Schema);
            Assert.DoesNotContain("rule_", schema);
            using var tools = System.Text.Json.JsonDocument.Parse(schema);
            var stun = Assert.Single(tools.RootElement.EnumerateArray(), tool => tool.GetProperty("name").GetString() == "stun");
            var args = stun.GetProperty("parameters").GetProperty("properties");
            Assert.True(args.TryGetProperty("ticks", out _));
            Assert.False(args.TryGetProperty("frames", out _));
            Assert.Equal(10, BondGeneratedRuleCommands.ToolCount);
            Assert.False(BondGeneratedCommands.TryBind(new FunctionCall("rule_when", "{\"trigger\":\"input_hit_button\"}"), out _));
            Assert.False(BondGeneratedRuleCommands.TryBind(new FunctionCall("hit", "{\"target\":\"my_target\"}"), out _));

            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var names = new global::Bond.Gen.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            const string text = "WHEN input HitButton THEN boost_power 35 for 180 frames";
            Assert.True(RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out ReactorDef expected).Error == TextError.None);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            var bond = BondLoop.Create(bondCfg, live.Tables);
            try
            {
                fixed (BondTables* tables = &live.Tables)
                {
                    var sink = new BondSaySink
                    {
                        Bond = bond,
                        Tables = tables,
                        Context = BondContext.Empty(0),
                        Issuer = 0,
                        ConfidenceBp = 10000,
                    };

                    void Say(string tool, string args)
                    {
                        Assert.True(BondGeneratedRuleCommands.TryBind(new FunctionCall(tool, args), out var cmd), tool + " " + args);
                        BondGeneratedRuleCommands.Dispatch(ref sink, cmd);
                    }

                    Say("rule_when", "{\"trigger\":\"input_hit_button\"}");
                    Assert.Equal(RuleReason.None, sink.LastRuleReason);
                    Say("rule_then", "{\"verb\":\"boost_power\",\"amount\":35,\"frames\":180}");
                    Assert.Equal(RuleReason.None, sink.LastRuleReason);
                    Say("rule_done", "{}");
                    Assert.Equal(RuleReason.None, sink.LastRuleReason);
                    Assert.True(sink.LastChain >= 0, "a single rule cannot loop");
                    Assert.Equal(1, sink.BuiltRule.Count);
                    Assert.True(RuleForm.Same(ref sink.BuiltRule.On, ref expected), "tool calls and the exact text must give the same rule");

                    Say("rule_confirm", "{}");
                    Assert.Equal(Verdict.Accepted, sink.LastResult.Verdict);
                    Assert.Equal(0, sink.BuiltRule.Count);
                }
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
