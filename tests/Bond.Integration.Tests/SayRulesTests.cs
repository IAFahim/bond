using System.Text;
using Bond.Lego;
using Bond.Unity.SvLego;
using Needle;
using Xunit;

namespace Bond.Integration.Tests
{
    public unsafe class SayRulesTests
    {
        static BondSayRuleOutcome Say(ref BondSaySink sink, string tool, string args)
        {
            Assert.True(BondGeneratedRuleCommands.TryBind(new FunctionCall(tool, args), out BondGeneratedRuleCommand call), tool + " " + args);
            return BondSayRules.Hear(ref sink, call);
        }

        static string Text(ref ReactorDef def)
        {
            var names = default(GeneratedRuleNames);
            var buffer = new byte[1024];
            TextResult w = RuleText.Write(ref def, buffer, ref names);
            return w.Ok ? Encoding.UTF8.GetString(buffer, 0, w.Position) : "unwritable " + w.Error;
        }

        [Fact]
        public void SpokenClausesBuildTheRuleTheTextSaysAndConfirmHandsItOverOnce()
        {
            var names = default(GeneratedRuleNames);
            const string text = "WHEN input HitButton IF Health < 50% of MaxHealth THEN boost_power 80 for 60 frames";
            Assert.True(RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out ReactorDef expected).Ok);

            using var tables = new BondGeneratedTables();
            BondConfig config = BondConfig.Default;
            config.Window = 256;
            config.KeepBack = 64;
            config.InputDelay = 0;
            var bond = BondLoop.Create(config, tables.Tables);
            try
            {
                fixed (BondTables* t = &tables.Tables)
                {
                    var sink = new BondSaySink { Bond = bond, Tables = t, Context = BondContext.Empty(0), ConfidenceBp = 10000 };

                    Assert.Equal(BondSayRuleStep.ConfirmPending, Say(ref sink, "rule_confirm", "{}").Step);
                    Assert.Equal(BondSayRuleStep.NotReady, Say(ref sink, "rule_done", "{}").Step);

                    BondSayRuleOutcome when = Say(ref sink, "rule_when", "{\"trigger\":\"input_hit_button\"}");
                    Assert.Equal(BondSayRuleStep.Clause, when.Step);
                    Assert.Equal(RuleReason.None, when.Reason);
                    Assert.Equal(RuleReason.None, Say(ref sink, "rule_if_value", "{\"stat\":\"health\",\"op\":\"lt\",\"value\":50,\"unit\":\"percent\",\"of_stat\":\"max_health\"}").Reason);
                    Assert.Equal(RuleReason.None, Say(ref sink, "rule_then", "{\"verb\":\"stun\",\"amount\":3}").Reason);
                    Assert.Equal(RuleReason.None, Say(ref sink, "rule_undo", "{}").Reason);
                    Assert.Equal(RuleReason.None, Say(ref sink, "rule_then", "{\"verb\":\"boost_power\",\"amount\":80,\"frames\":60}").Reason);

                    BondSayRuleOutcome done = Say(ref sink, "rule_done", "{}");
                    Assert.Equal(BondSayRuleStep.Ready, done.Step);
                    Assert.True(RuleForm.Same(ref done.Rule, ref expected), Text(ref done.Rule));

                    BondSayRuleOutcome confirm = Say(ref sink, "rule_confirm", "{}");
                    Assert.Equal(BondSayRuleStep.Arm, confirm.Step);
                    Assert.True(RuleForm.Same(ref confirm.Rule, ref expected));
                    Assert.Equal(0, bond.Reactors.ArmedCount);
                    Assert.Equal(BondSayRuleStep.ConfirmPending, Say(ref sink, "rule_confirm", "{}").Step);
                    Assert.Equal(BondSayRuleStep.NotReady, Say(ref sink, "rule_done", "{}").Step);

                    Say(ref sink, "rule_when", "{\"trigger\":\"event_low_health\"}");
                    Assert.Equal(BondSayRuleStep.Cancelled, Say(ref sink, "rule_cancel", "{}").Step);
                    Assert.Equal(BondSayRuleStep.NotReady, Say(ref sink, "rule_done", "{}").Step);
                }
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
