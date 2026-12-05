using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;

namespace Bond.Unity
{
    public sealed class RuleAnalysisResult
    {
        public bool Ok;
        public TextError ParseError;
        public int ErrorPosition;
        public string CanonicalText = string.Empty;
        /// <summary>The same rule in friendlier words (RuleWords). Shown next to the exact text, never instead of it.</summary>
        public string Words = string.Empty;
        public ReactorDef Definition;
        public bool HasLoop;
        public int LoopCount;
        public int LongestChain;
        public bool CapNeverCuts;
        public string LoopSummary = string.Empty;
        public int MatchingRuleCount;
        public bool CanFire;
        public int ScenarioCount;
    }

    public sealed class LiveGrantSummary
    {
        public uint GrantId;
        public ushort Verb;
        public ushort Target;
        public int Amount;            // Grant.Amount: flag count, host amount or reactor id
        public uint Expire;
        public GrantKind Kind;
        public string Description = string.Empty;
    }

    public sealed class TraceEntrySummary
    {
        public uint Frame;
        public BondTraceKind Kind;
        public Verdict Verdict;
        public Reason Reason;
        public uint Value;
        public ulong StateHash;
        public string Text = string.Empty;
    }

    /// <summary>
    /// Managed authoring bridge wrapping Bond.Core RuleText + Bond.Author Loops & RuleChecks.
    /// Zero allocation guarantees apply to ECS simulation stepping; authoring runs only when a sentence/rule is edited or armed.
    /// </summary>
    public static unsafe class BondAuthorHelper
    {
        public static RuleAnalysisResult AnalyzeRule(BondArenaRuntime* rt, string ruleText)
        {
            var res = new RuleAnalysisResult();
            if (rt == null || rt->Initialized == 0)
            {
                res.ParseError = TextError.UnknownName;
                res.LoopSummary = "Runtime not initialized";
                return res;
            }
            if (string.IsNullOrWhiteSpace(ruleText))
            {
                res.ParseError = TextError.Expected;
                res.LoopSummary = "Enter a rule like: WHEN input Hit THEN Thorns 35";
                return res;
            }

            string trimmed = ruleText.Trim();
            byte[] utf8 = Encoding.UTF8.GetBytes(trimmed);
            BondArenaRuleNames names = rt->GetRuleNames();
            TextResult tr = RuleText.Parse(utf8, ref names, out ReactorDef def);
            // The typed door takes the exact text or the friendlier words; the exact text starts with WHEN.
            if (!tr.Ok && !trimmed.StartsWith("WHEN ", StringComparison.Ordinal))
                tr = RuleWords.Parse(trimmed, ref names, out def);
            res.ParseError = tr.Error;
            res.ErrorPosition = tr.Position;
            res.Definition = def;

            if (!tr.Ok)
            {
                res.Ok = false;
                res.LoopSummary = $"Parse error ({tr.Error} at {tr.Position})";
                return res;
            }

            byte[] canonicalBuf = new byte[512];
            TextResult written = RuleText.Write(ref def, canonicalBuf, ref names);
            if (written.Ok && written.Position > 0)
                res.CanonicalText = Encoding.UTF8.GetString(canonicalBuf, 0, written.Position);
            else
                res.CanonicalText = trimmed;
            if (RuleWords.Write(ref def, ref names, out string words).Ok) res.Words = words;

            var armedDefs = CollectArmedDefinitions(rt, out var armedGrantIds);
            var combined = new ReactorDef[armedDefs.Count + 1];
            for (int i = 0; i < armedDefs.Count; i++) combined[i] = armedDefs[i];
            combined[armedDefs.Count] = def;

            LoopReport report = Loops.Check(combined, ref rt->Tables, rt->Config.DepthFrames);
            res.HasLoop = report.Loops.Count > 0;
            res.LoopCount = report.Loops.Count;
            res.LongestChain = report.LongestChain;
            res.CapNeverCuts = report.CapNeverCuts(rt->Config.MaxDepth);
            res.MatchingRuleCount = armedDefs.Count;

            try
            {
                RuleVars vars = BuildArenaVars(rt);
                res.ScenarioCount = RuleChecks.Scenarios(def, vars, out Truth canFire, out _, out _).Count;
                // Only False is proof the rule can never fire; Unknown stays "may fire", like the catch below.
                res.CanFire = canFire != Truth.False;
            }
            catch
            {
                res.CanFire = true;
                res.ScenarioCount = 0;
            }

            if (report.Loops.Count > 0)
            {
                Loop first = report.Loops[0];
                var sb = new StringBuilder();
                sb.Append("LOOP DETECTED (").Append(first.Kind).Append("): ");
                for (int i = 0; i < first.Path.Length; i++)
                {
                    if (i > 0) sb.Append(" -> ");
                    int idx = first.Path[i];
                    sb.Append(idx == armedDefs.Count ? "[Proposed]" : $"#[{(idx < armedGrantIds.Count ? armedGrantIds[idx] : (uint)idx)}]");
                }
                sb.Append(" | longest=").Append(report.LongestChain);
                res.LoopSummary = sb.ToString();
            }
            else if (report.LongestChain > 0)
            {
                res.LoopSummary = $"No loops | chain={report.LongestChain} (cap={rt->Config.MaxDepth})";
            }
            else
            {
                res.LoopSummary = "Acyclic | safe to arm";
            }

            res.Ok = true;
            return res;
        }

        public static List<ReactorDef> CollectArmedDefinitions(BondArenaRuntime* rt, out List<uint> grantIds)
        {
            var list = new List<ReactorDef>();
            grantIds = new List<uint>();
            if (rt == null || rt->Initialized == 0) return list;

            Ledger ledger = rt->Loop.Ledger;
            Reactors reactors = rt->Loop.Reactors;
            for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
            {
                Grant* g = ledger.At(e);
                if (g->Kind == GrantKind.Reactor && reactors.IsDefined((int)g->Amount))
                {
                    ReactorDef* pDef = reactors.Def((int)g->Amount);
                    if (pDef != null)
                    {
                        list.Add(*pDef);
                        grantIds.Add(g->Id);
                    }
                }
            }
            return list;
        }

        public static AdmitResult ArmRule(BondArenaRuntime* rt, string ruleText, ushort issuer, ushort confidenceBp, out RuleAnalysisResult analysis)
        {
            analysis = AnalyzeRule(rt, ruleText);
            if (!analysis.Ok || rt == null)
            {
                AdmitResult r = default;
                r.Verdict = Verdict.Rejected;
                r.Reason = Reason.BadShape;
                return r;
            }

            ReactorDef def = analysis.Definition;
            int defId = rt->Loop.FindReactor(ref def);
            bool fresh = defId < 0;
            if (fresh) defId = rt->Loop.DefineReactor(ref def);
            if (defId < 0)
            {
                AdmitResult r = default;
                r.Verdict = Verdict.Rejected;
                r.Reason = Reason.BadShape;
                return r;
            }

            BondCommand cmd = default;
            cmd.Verb = BondArenaIds.VerbArmReactor;
            cmd.Who = Who.Me;
            cmd.Presence = Has.Arg0;
            cmd.Arg0 = (uint)defId;

            BondContext ctx = BondContext.Empty(rt->CurrentFrame);
            ctx.Speaker = 0;

            AdmitResult admit = rt->Loop.Admit(ref cmd, ref ctx, issuer, confidenceBp, rt->CurrentFrame);
            if (fresh && admit.Verdict == Verdict.Rejected) rt->Loop.UndefineReactor(defId);
            rt->LastStateHash = BondArenaRuntime.ComputeWorldHash(rt);
            BondArenaRuntime.RecordTrace(rt, BondTraceKind.Rule, admit.Verdict, admit.Reason, admit.FirstGrant, rt->LastStateHash, analysis.CanonicalText);
            return admit;
        }

        public static string FormatCanonicalRule(BondArenaRuntime* rt, ref ReactorDef def)
        {
            if (rt == null) return string.Empty;
            byte[] buf = new byte[512];
            BondArenaRuleNames names = rt->GetRuleNames();
            TextResult res = RuleText.Write(ref def, buf, ref names);
            return res.Ok && res.Position > 0 ? Encoding.UTF8.GetString(buf, 0, res.Position) : "<rule>";
        }

        public static List<LiveGrantSummary> GetLiveGrants(BondArenaRuntime* rt)
        {
            var result = new List<LiveGrantSummary>();
            if (rt == null || rt->Initialized == 0) return result;
            Ledger ledger = rt->Loop.Ledger;
            Reactors reactors = rt->Loop.Reactors;
            BondArenaRuleNames names = rt->GetRuleNames();
            byte[] buf = new byte[256];

            for (int e = ledger.NextLive(0); e >= 0; e = ledger.NextLive(e + 1))
            {
                Grant* g = ledger.At(e);
                var item = new LiveGrantSummary
                {
                    GrantId = g->Id,
                    Verb = g->Verb,
                    Target = (ushort)g->Target,
                    Amount = g->Amount,
                    Expire = g->Expire,
                    Kind = g->Kind
                };
                if (g->Kind == GrantKind.Reactor && reactors.IsDefined((int)g->Amount))
                {
                    ReactorDef* pDef = reactors.Def((int)g->Amount);
                    item.Description = FormatCanonicalRule(rt, ref *pDef);
                }
                else
                {
                    int len = names.NameOf(NameKind.Verb, g->Verb, buf);
                    string vName = len > 0 ? Encoding.UTF8.GetString(buf, 0, len) : $"Verb#{g->Verb}";
                    string exp = g->Expire == uint.MaxValue ? "inf" : $"@{g->Expire}";
                    item.Description = $"{vName} u{g->Target} amt={g->Amount} ({exp})";
                }
                result.Add(item);
            }
            return result;
        }

        public static List<TraceEntrySummary> GetRecentTrace(BondArenaRuntime* rt, int maxItems)
        {
            var result = new List<TraceEntrySummary>();
            if (rt == null || rt->Initialized == 0 || rt->TraceWriteSeq == 0) return result;

            int total = (int)rt->TraceWriteSeq;
            int count = Math.Min(maxItems, Math.Min(total, BondArenaRuntime.TraceCapacity));
            for (int i = 0; i < count; i++)
            {
                int seqIdx = total - 1 - i;
                BondTraceEntry* entry = rt->TraceEntries + (seqIdx & (BondArenaRuntime.TraceCapacity - 1));
                int len = entry->Length;
                if (len > BondTraceEntry.MaxTextBytes) len = BondTraceEntry.MaxTextBytes;
                string txt = len > 0 ? Encoding.UTF8.GetString(entry->Text, len) : string.Empty;
                result.Add(new TraceEntrySummary
                {
                    Frame = entry->Frame,
                    Kind = entry->Kind,
                    Verdict = (Verdict)entry->Verdict,
                    Reason = (Reason)entry->Reason,
                    Value = entry->Value,
                    StateHash = entry->StateHash,
                    Text = txt
                });
            }
            return result;
        }

        public static RuleVars BuildArenaVars(BondArenaRuntime* rt)
        {
            long maxHp = Math.Max(100, rt->Params.MaxHp * 2);
            var vars = new RuleVars
            {
                LaneRange = id => id switch
                {
                    BondArenaIds.LaneHealth => (0L, maxHp),
                    BondArenaIds.LaneMaxHealth => (1L, maxHp),
                    BondArenaIds.LaneShield => (0L, 2000L),
                    BondArenaIds.LaneThorns => (0L, 1000L),
                    BondArenaIds.LaneSpeed => (-500L, 1000L),
                    BondArenaIds.LanePosX => (-30000L, 30000L),
                    BondArenaIds.LanePosY => (-30000L, 30000L),
                    BondArenaIds.LaneInvuln => (0L, 1L),
                    _ => ((long lo, long hi)?)null
                }
            };
            vars.Lane(BondArenaIds.LaneHealth);
            vars.Lane(BondArenaIds.LaneMaxHealth);
            vars.Lane(BondArenaIds.LaneShield);
            vars.Lane(BondArenaIds.LaneThorns);
            vars.Lane(BondArenaIds.LaneSpeed);
            vars.Lane(BondArenaIds.LanePosX);
            vars.Lane(BondArenaIds.LanePosY);
            vars.Lane(BondArenaIds.LaneInvuln);
            vars.Event(BondArenaIds.EventLowHealth);
            vars.Event(BondArenaIds.EventShielded);
            vars.Event(BondArenaIds.EventInvisible);
            vars.Event(BondArenaIds.EventEnraged);
            return vars;
        }
    }
}
