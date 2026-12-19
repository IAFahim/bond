using System;
using System.Collections.Generic;
using System.Text;
using Bond.Lego;
using Bond.Unity.Timeline.Editor;

namespace Bond.Unity.Sv.Tl.Editor
{
    public sealed class BondLegoCueVerbs : IBondCueVerbs
    {
        public string PackName => "sv Lego pack (packs/lego)";

        public IReadOnlyList<string> Verbs
        {
            get
            {
                var names = default(GeneratedRuleNames);
                var verbs = new List<string>(BondGeneratedTables.GeneratedVerbCount);
                Span<byte> buffer = stackalloc byte[256];
                for (uint v = 0; v < BondGeneratedTables.GeneratedVerbCount; v++)
                {
                    int n = names.NameOf(NameKind.Verb, v, buffer);
                    verbs.Add(n < 0 ? "verb " + v : Encoding.UTF8.GetString(buffer.Slice(0, n)));
                }
                return verbs;
            }
        }
    }
}
