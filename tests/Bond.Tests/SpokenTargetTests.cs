using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Bond.Tests
{
    static class SpokenTargetTests
    {
        const uint TextTargetVerb = (1u << (int)Who.Me) | (1u << (int)Who.MyTarget) | (1u << (int)Who.Named);
        const uint NoNamesVerb = (1u << (int)Who.Me) | (1u << (int)Who.MyTarget);

        static readonly string[] Cast = { "beast", "tank", "Big Tank", "orc boss", "vampire", "rifleman" };

        static NameTable TableOf(IEnumerable<string> unitNames)
        {
            NameTable table = NameTable.Create(64);
            uint slot = 0;
            foreach (string unitName in unitNames) table.Add(Hash64.Name(Encoding.UTF8.GetBytes(unitName)), slot++);
            return table;
        }

        static BondCommand Said(Who who) => new BondCommand { Who = who };

        static (TargetFix Fix, BondCommand Command) Fast(string sentence, Who modelSaid, NameTable table, uint allowed)
        {
            BondCommand command = Said(modelSaid);
            TargetFix fix = SpokenTargets.Fix(Encoding.UTF8.GetBytes(sentence), ref command, table, allowed);
            return (fix, command);
        }

        static ulong NameHash(string unitName) => Hash64.Name(Encoding.UTF8.GetBytes(unitName));

        public static void A_name_the_sentence_says_beats_a_generic_my_target()
        {
            T.Begin("spoken targets");
            NameTable table = TableOf(Cast);
            try
            {
                var hitTheBeast = Fast("hit the beast for 30", Who.MyTarget, table, TextTargetVerb);
                T.Equal(TargetFix.NamedInSentence, hitTheBeast.Fix, "a cast name in the sentence replaces my_target");
                T.Equal(Who.Named, hitTheBeast.Command.Who, "now a name");
                T.Equal(NameHash("beast"), hitTheBeast.Command.NameHash, "the beast's name");

                T.Equal(NameHash("orc boss"), Fast("Burn the Orc  Boss!", Who.MyTarget, table, TextTargetVerb).Command.NameHash, "case, spacing and punctuation do not matter");
                T.Equal(NameHash("big tank"), Fast("hit the big tank", Who.MyTarget, table, TextTargetVerb).Command.NameHash, "the longer name wins over the name inside it");
                T.Equal(NameHash("beast"), Fast("hit the beast, yes the beast", Who.MyTarget, table, TextTargetVerb).Command.NameHash, "the same name twice is one name");

                T.Equal(TargetFix.Kept, Fast("hit my target and the tank", Who.MyTarget, table, TextTargetVerb).Fix, "the sentence says target: the model's my_target stays");
                T.Equal(TargetFix.Kept, Fast("hit the beast and the tank", Who.MyTarget, table, TextTargetVerb).Fix, "two names: no guess");
                T.Equal(TargetFix.Kept, Fast("hit the beastly one", Who.MyTarget, table, TextTargetVerb).Fix, "a name inside another word is not the name");
                T.Equal(TargetFix.Kept, Fast("heal me, the beast hit me", Who.Me, table, TextTargetVerb).Fix, "only my_target is corrected: me stays me");
                T.Equal(TargetFix.Kept, Fast("hit the beast", Who.MyTarget, table, NoNamesVerb).Fix, "a verb that takes no names is never corrected");
                T.Equal(TargetFix.Kept, Fast("hit the goblin", Who.MyTarget, table, TextTargetVerb).Fix, "a name no unit has is not a name");
                T.Equal(TargetFix.Kept, Fast("hit the beast " + string.Concat(System.Linq.Enumerable.Repeat("and ", 70)) + "no, my target", Who.MyTarget, table, TextTargetVerb).Fix, "a sentence longer than the words read keeps my_target");
            }
            finally { table.Dispose(); }

            NameTable twins = TableOf(new[] { "tank", "tank", "beast" });
            try
            {
                var twin = Fast("hit the tank", Who.MyTarget, twins, TextTargetVerb);
                T.Equal(TargetFix.NamedInSentence, twin.Fix, "a name two units share still becomes the name");
                T.Equal(NameHit.Ambiguous, twins.Lookup(twin.Command.NameHash, out _), "so Bond refuses it as ambiguous instead of hitting my_target");
            }
            finally { twins.Dispose(); }
        }

        static string[] SlowWords(string sentence)
        {
            var words = new List<string>();
            foreach (string raw in sentence.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int start = 0, end = raw.Length;
                while (start < end && SlowEdge(raw[start])) start++;
                while (end > start && SlowEdge(raw[end - 1])) end--;
                if (end > start) words.Add(AsciiLower(raw.Substring(start, end - start)));
            }
            return words.ToArray();
        }

        static string AsciiLower(string text) => new string(text.Select(c => c >= 'A' && c <= 'Z' ? (char)(c + 32) : c).ToArray());

        static bool SlowEdge(char c) => c < 0x80 && !char.IsLetterOrDigit(c) && c != '_' && c != '-';

        static (TargetFix Fix, ulong Hash) Slow(string sentence, Who modelSaid, IList<string> unitNames, uint allowed)
        {
            if (modelSaid != Who.MyTarget || (allowed & (1u << (int)Who.Named)) == 0 || unitNames.Count == 0) return (TargetFix.Kept, 0);
            string[] words = SlowWords(sentence).Take(SpokenTargets.MaxSentenceWords).ToArray();
            if (words.Any(w => w == "target" || w == "targets" || w == "my_target")) return (TargetFix.Kept, 0);
            var known = new HashSet<string>(unitNames.Select(n => AsciiLower(string.Join(" ", n.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)))));
            var spans = new List<(int First, int Last, string Name)>();
            for (int length = Math.Min(SpokenTargets.MaxNameWords, words.Length); length >= 1; length--)
                for (int first = 0; first + length <= words.Length; first++)
                {
                    int last = first + length - 1;
                    if (spans.Any(s => first >= s.First && last <= s.Last)) continue;
                    string joined = string.Join(" ", words, first, length);
                    if (known.Contains(joined)) spans.Add((first, last, joined));
                }
            var distinct = spans.Select(s => s.Name).Distinct().ToList();
            if (distinct.Count != 1) return (TargetFix.Kept, 0);
            return (TargetFix.NamedInSentence, Hash64.Name(Encoding.UTF8.GetBytes(distinct[0])));
        }

        public static void Spoken_targets_match_their_slow_form()
        {
            T.Begin("spoken targets slow form");
            string[] namePool = { "beast", "tank", "big tank", "orc boss", "vampire", "phoenix", "rifle man", "x-7", "zoë" };
            string[] filler = { "hit", "the", "heal", "me", "my", "for", "30", "and", "a", "burn", "beastly", "tanks", "boss", "big", "now", "please", "target", "my_target", "Target!", "orc", "x" };
            string[] edges = { "", ",", "!", ".", "\"", "(", ")", "?" };
            Rng rng = new Rng(4242);
            int fixedCount = 0, keptCount = 0;
            for (int round = 0; round < 20000; round++)
            {
                var unitNames = new List<string>();
                int unitCount = rng.Below(5);
                for (int u = 0; u < unitCount; u++) unitNames.Add(namePool[rng.Below(namePool.Length)]);
                var sentence = new StringBuilder();
                int wordCount = 1 + rng.Below(12);
                for (int w = 0; w < wordCount; w++)
                {
                    if (w > 0) sentence.Append(rng.Below(5) == 0 ? "  " : " ");
                    string word = rng.Below(3) == 0 ? namePool[rng.Below(namePool.Length)] : filler[rng.Below(filler.Length)];
                    if (rng.Below(4) == 0) word = word.ToUpperInvariant();
                    sentence.Append(edges[rng.Below(edges.Length)]).Append(word).Append(edges[rng.Below(edges.Length)]);
                }
                Who modelSaid = rng.Below(6) == 0 ? Who.Me : Who.MyTarget;
                uint allowed = rng.Below(8) == 0 ? NoNamesVerb : TextTargetVerb;

                NameTable table = TableOf(unitNames);
                try
                {
                    var fast = Fast(sentence.ToString(), modelSaid, table, allowed);
                    var slow = Slow(sentence.ToString(), modelSaid, unitNames, allowed);
                    T.Equal(slow.Fix, fast.Fix, "fix for \"" + sentence + "\" with [" + string.Join(", ", unitNames) + "]");
                    if (slow.Fix == TargetFix.NamedInSentence)
                    {
                        fixedCount++;
                        T.Equal(slow.Hash, fast.Command.NameHash, "name for \"" + sentence + "\"");
                        T.Equal(Who.Named, fast.Command.Who, "a fixed command names its unit");
                    }
                    else
                    {
                        keptCount++;
                        T.Equal(modelSaid, fast.Command.Who, "a kept command is unchanged");
                    }
                }
                finally { table.Dispose(); }
            }
            T.Check(fixedCount > 1000 && keptCount > 1000, "both outcomes are common: " + fixedCount + " fixed, " + keptCount + " kept");
        }

        public static void Spoken_targets_allocate_nothing()
        {
            T.Begin("spoken targets allocation");
            NameTable table = TableOf(Cast);
            try
            {
                byte[] sentence = Encoding.UTF8.GetBytes("burn the orc boss with fire for 40");
                BondCommand command = default;
                for (int i = 0; i < 100; i++) { command.Who = Who.MyTarget; SpokenTargets.Fix(sentence, ref command, table, TextTargetVerb); }
                long allocated = -1;
                for (int pass = 0; pass < 4 && allocated != 0; pass++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 10000; i++) { command.Who = Who.MyTarget; SpokenTargets.Fix(sentence, ref command, table, TextTargetVerb); }
                    allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                }
                T.Equal(0L, allocated, "a warm pass of 10,000 fixes allocates nothing");
            }
            finally { table.Dispose(); }
        }
    }
}
