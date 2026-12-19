using System.Collections.Generic;
using Bond.Lego;
using Bond.Unity.Editor;
using Bond.Unity.Sv;

namespace Bond.Unity.SvLego.Editor
{
    public sealed class BondLegoStudioPack : IBondStudioPack
    {
        public string Name => "sv Lego pack (packs/lego)";

        public IReadOnlyList<string> Rules => BondGeneratedRules.Texts;

        public BondStudioCheck Check(string rule)
        {
            using var tables = new BondGeneratedTables();
            BondConfig config = BondConfig.Default;
            config.Window = 256;
            config.KeepBack = 64;
            config.InputDelay = 0;
            BondLoop bond = BondLoop.Create(config, tables.Tables);
            try
            {
                var names = default(GeneratedRuleNames);
                BondSvRuleCheck check = BondSvRules.Check(bond, ref tables.Tables, ref names, rule, BondSvLegoSession.LaneRange);
                return new BondStudioCheck
                {
                    Canonical = check.Ok ? check.Exact + (check.Words.Length > 0 ? "\n" + check.Words : "") : string.Empty,
                    Report = check.Ok ? check.Summary : "error: " + check.Summary,
                    Scenario = check.Ok ? "CanFire=" + check.CanFire + " | MC/DC Boundary Scenarios=" + check.Scenarios + " | LongestChain=" + check.LongestChain : "ParseError=" + check.Error + " @ byte " + check.ErrorPosition,
                };
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
