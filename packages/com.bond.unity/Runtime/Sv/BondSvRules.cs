using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;

namespace Bond.Unity.Sv
{
    public sealed class BondSvRuleCheck
    {
        public bool Ok;
        public TextError Error;
        public int ErrorPosition;
        public ReactorDef Definition;
        public string Exact = string.Empty;
        public string Words = string.Empty;
        public bool HasLoop;
        public int LongestChain;
        public bool CanFire = true;
        public int Scenarios;
        public string Summary = string.Empty;
    }

    public static unsafe class BondSvRules
    {
        public static BondSvRuleCheck Check<TNames>(BondLoop bond, ref BondTables tables, ref TNames names, string text,
                                                    Func<ushort, (long lo, long hi)?> laneRange = null)
            where TNames : struct, IRuleNames
        {
            var res = new BondSvRuleCheck();
            string trimmed = (text ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                res.Error = TextError.Expected;
                res.Summary = "Type a rule: WHEN input HitButton THEN boost_power 35 for 180 frames, or in words.";
                return res;
            }
            TextResult tr = RuleText.Parse(Encoding.UTF8.GetBytes(trimmed), ref names, out ReactorDef def);
            if (!tr.Ok && !trimmed.StartsWith("WHEN ", StringComparison.Ordinal))
                tr = RuleWords.Parse(trimmed, ref names, out def);
            res.Error = tr.Error;
            res.ErrorPosition = tr.Position;
            if (!tr.Ok)
            {
                res.Summary = "Not a rule: " + Explain(tr.Error) + " at " + tr.Position;
                return res;
            }
            res.Definition = def;

            byte[] buffer = new byte[1024];
            TextResult w = RuleText.Write(ref def, buffer, ref names);
            res.Exact = w.Ok ? Encoding.UTF8.GetString(buffer, 0, w.Position) : trimmed;
            if (RuleWords.Write(ref def, ref names, out string words).Ok) res.Words = words;

            RuleReason problem = RuleForm.CheckRule(ref def, ref tables, out int i, out Reason wrong);
            if (problem != RuleReason.None)
            {
                if (i < 0)
                {
                    res.Error = TextError.Malformed;
                    res.Summary = problem == RuleReason.HoldNeedsAGrant
                        ? "HELD needs a grant without a duration for every effect."
                        : "Check the rule: " + problem;
                    return res;
                }
                Effect effect = i == 0 ? def.E0 : i == 1 ? def.E1 : i == 2 ? def.E2 : def.E3;
                res.Error = TextError.BadNumber;
                res.Summary = "This rule would do nothing: " + Explain(wrong, NameOf(ref names, effect.Verb), tables.Verbs + effect.Verb);
                return res;
            }

            List<ReactorDef> armed = Armed(bond, out _);
            var all = new ReactorDef[armed.Count + 1];
            armed.CopyTo(all);
            all[armed.Count] = def;
            LoopReport report = Loops.Check(all, ref tables, bond.Config.DepthFrames);
            res.HasLoop = report.Loops.Count > 0;
            res.LongestChain = report.LongestChain;

            try
            {
                var vars = new RuleVars { LaneRange = laneRange };
                res.Scenarios = RuleChecks.Scenarios(def, vars, out Truth canFire, out _, out _).Count;
                res.CanFire = canFire != Truth.False;
            }
            catch (Exception)
            {
                res.CanFire = true;
            }

            if (res.HasLoop) res.Summary = "LOOP: this rule and the armed ones can feed each other (" + report.Loops[0].Kind + "); the depth cap will cut it after " + bond.Config.MaxDepth + " hops";
            else if (!res.CanFire) res.Summary = "This rule can never fire with the pack's value ranges";
            else res.Summary = "No loop | longest chain " + Math.Max(1, report.LongestChain) + " | " + res.Scenarios + " test cases";
            res.Ok = true;
            return res;
        }

        public static AdmitResult Arm<TKernels, THost>(BondSvDriver<TKernels, THost> driver, BondSvRuleCheck rule, ushort armVerb, ushort issuer, int confidenceBp)
            where TKernels : struct, global::Sv.Host.IPackKernels
            where THost : struct, IHostOpHandler
        {
            AdmitResult r = default;
            if (rule == null || !rule.Ok) { r.Verdict = Verdict.Rejected; r.Reason = Reason.BadShape; return r; }
            ReactorDef def = rule.Definition;
            int id = driver.Bond.FindReactor(ref def);
            bool fresh = id < 0;
            if (fresh) id = driver.Bond.DefineReactor(ref def);
            if (id < 0) { r.Verdict = Verdict.Rejected; r.Reason = Reason.BadShape; return r; }
            var cmd = new BondCommand { Verb = armVerb, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)id };
            var ctx = BondContext.Empty(driver.Frame);
            r = driver.Admit(ref cmd, ref ctx, issuer, confidenceBp);
            if (fresh && r.Verdict == Verdict.Rejected) driver.Bond.UndefineReactor(id);
            return r;
        }

        public static List<ReactorDef> Armed(BondLoop bond, out List<uint> grants)
        {
            var list = new List<ReactorDef>();
            grants = new List<uint>();
            Ledger ledger = bond.Ledger;
            Reactors reactors = bond.Reactors;
            for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
            {
                Grant* g = ledger.At(e);
                if (g->Kind != GrantKind.Reactor || !reactors.IsDefined(g->Amount)) continue;
                ReactorDef* d = reactors.Def(g->Amount);
                if (d == null) continue;
                list.Add(*d);
                grants.Add(g->Id);
            }
            return list;
        }

        public static string Text<TNames>(ref ReactorDef def, ref TNames names) where TNames : struct, IRuleNames
        {
            byte[] buffer = new byte[1024];
            TextResult w = RuleText.Write(ref def, buffer, ref names);
            return w.Ok ? Encoding.UTF8.GetString(buffer, 0, w.Position) : "<rule>";
        }

        static string NameOf<TNames>(ref TNames names, uint verb) where TNames : struct, IRuleNames
        {
            var buffer = new byte[256];
            int length = names.NameOf(NameKind.Verb, verb, buffer);
            return length > 0 ? Encoding.UTF8.GetString(buffer, 0, length) : "verb " + verb;
        }

        static string Explain(Reason reason, string verb, VerbRow* row)
        {
            switch (reason)
            {
                case Reason.AmountOutOfRange: return verb + " takes a number from " + row->Min + " to " + row->Max + ".";
                case Reason.DurationNotAllowed: return verb + " happens at once, so it takes no frames.";
                case Reason.DurationOutOfRange: return verb + " lasts at most " + row->MaxFrames + " frames.";
                default: return verb + " is refused (" + reason + ").";
            }
        }

        public static string Explain(TextError error)
        {
            switch (error)
            {
                case TextError.UnknownName: return "a name the pack does not have";
                case TextError.BadName: return "a name that cannot be read (an open quote?)";
                case TextError.Expected: return "a word is missing or out of place";
                case TextError.BadNumber: return "a number that does not fit";
                case TextError.TooMany: return "more than 4 conditions or 4 effects";
                case TextError.NeverTrue: return "the conditions contradict each other";
                case TextError.Trailing: return "words after the end of the rule";
                default: return error.ToString();
            }
        }
    }
}
