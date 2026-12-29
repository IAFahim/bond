using Bond.Lego;

namespace Bond.Unity.SvLego
{
    public enum BondSayRuleStep : byte
    {
        Clause = 0,
        Ready = 1,
        NotReady = 2,
        Arm = 3,
        ConfirmPending = 4,
        Cancelled = 5,
    }

    public struct BondSayRuleOutcome
    {
        public BondSayRuleStep Step;
        public RuleReason Reason;
        public ReactorDef Rule;
        public int Chain;
    }

    public static class BondSayRules
    {
        public static BondSayRuleOutcome Hear(ref BondSaySink sink, in BondGeneratedRuleCommand call)
        {
            var outcome = new BondSayRuleOutcome();
            switch (call.Kind)
            {
                case BondGeneratedRuleCommandKind.RuleConfirm:
                    if (sink.BuiltRule.Count == 0)
                    {
                        outcome.Step = BondSayRuleStep.ConfirmPending;
                        return outcome;
                    }
                    outcome.Step = BondSayRuleStep.Arm;
                    outcome.Rule = sink.BuiltRule.On;
                    Forget(ref sink);
                    return outcome;
                case BondGeneratedRuleCommandKind.RuleCancel:
                    outcome.Step = BondSayRuleStep.Cancelled;
                    Forget(ref sink);
                    return outcome;
                case BondGeneratedRuleCommandKind.RuleDone:
                    BondGeneratedRuleCommands.Dispatch(ref sink, call);
                    outcome.Reason = sink.LastRuleReason;
                    outcome.Chain = sink.LastChain;
                    outcome.Step = sink.LastRuleReason == RuleReason.None && sink.BuiltRule.Count > 0 ? BondSayRuleStep.Ready : BondSayRuleStep.NotReady;
                    if (outcome.Step == BondSayRuleStep.Ready) outcome.Rule = sink.BuiltRule.On;
                    return outcome;
                default:
                    sink.LastRuleReason = RuleReason.None;
                    sink.BuiltRule = default;
                    BondGeneratedRuleCommands.Dispatch(ref sink, call);
                    outcome.Reason = sink.LastRuleReason;
                    return outcome;
            }
        }

        static void Forget(ref BondSaySink sink)
        {
            sink.Draft.Clear();
            sink.BuiltRule = default;
            sink.LastRuleReason = RuleReason.None;
        }
    }
}
