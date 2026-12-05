using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;

namespace Bond.Unity.Sv
{
    /// <summary>What a typed rule is, before it is armed.</summary>
    public sealed class BondSvRuleCheck
    {
        public bool Ok;
        public TextError Error;
        public int ErrorPosition;
        public ReactorDef Definition;
        /// <summary>The exact text: what the person confirms.</summary>
        public string Exact = string.Empty;
        /// <summary>The same rule in words (RuleWords), shown next to the exact text.</summary>
        public string Words = string.Empty;
        public bool HasLoop;
        public int LongestChain;
        public bool CanFire = true;
        public int Scenarios;
        /// <summary>One line for the person: the error, the loop, or that it is safe to arm.</summary>
        public string Summary = string.Empty;
    }

    /// <summary>
    /// The rule tools for any pack: read a rule typed as exact text or in words, check it against the rules
    /// already armed (loops, chain length), make its test cases, and arm it through Admit like any command.
    /// Cold path: runs when a rule is typed or armed, never per frame.
    /// </summary>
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

        /// <summary>Arms a checked rule: defines the reactor and admits the pack's arm verb for it.</summary>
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

        /// <summary>The reactor definitions armed now, with the grant that holds each one.</summary>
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
