using System;
using System.Collections.Generic;
using System.Text;
using Bond.Author;

namespace Bond.Tests
{
    /// <summary>
    /// The depth cap with a cause list: it cuts real chains and nothing else, a rule set the loop check
    /// calls safe is never cut, and all of it stays exact under rewind.
    /// </summary>
    static unsafe class ChainTests
    {
        static ReactorDef Rule(string text)
        {
            ToyNames names = default;
            ReactorDef d;
            TextResult r = RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out d);
            if (!r.Ok) throw new InvalidOperationException("bad rule text in a test: " + text + " (" + r.Error + " at " + r.Position + ")");
            return d;
        }

        static void Arm(Rig rig, ReactorDef def)
        {
            int id = rig.Bond.DefineReactor(ref def);
            AdmitResult r = rig.Say(Rig.Designer, Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)id), rig.Ctx());
            if (id < 0 || r.Verdict != Verdict.Accepted) throw new InvalidOperationException("could not arm a test rule");
        }

        // ================================================================== by hand

        /// <summary>A unit that triggers one rule on ten frames in a row. Nothing loops, so nothing should be cut.</summary>
        public static void The_cap_cuts_only_real_chains()
        {
            T.Begin("cap and causes");
            const ushort Hit = 0;
            for (int mode = 0; mode < 2; mode++)
            {
                using (Rig rig = new Rig(64, BondConfig.Default))
                {
                    bool causes = mode == 1;
                    if (causes) rig.FillCauses();
                    Arm(rig, Rule("WHEN input Hit IF Health < 50% of MaxHealth THEN Xyz for 30 frames"));
                    rig.SayTo(Rig.Script, Rig.VHit, 10, amount: 60);
                    rig.Frame();
                    for (int i = 0; i < 10; i++)
                    {
                        rig.InputEdges.Add(new Edge(EdgeKind.Input, Hit, 10));
                        rig.Frame();
                    }
                    rig.Frame();
                    if (!causes)
                    {
                        // No cause list: every reactor op marks its unit for every edge. Three fires, then the
                        // mark of the third (depth 3) blocks for the four frames it lives, then three more.
                        T.Equal(6L, rig.Bond.Stats.Fires, "without a cause list: fires");
                        T.Equal(4L, rig.Bond.Stats.Suppressed, "without a cause list: cut, although nothing loops");
                        T.Equal(6, rig.Lane(10, MiniSv.CanXyz), "six grants");
                    }
                    else
                    {
                        // With it: Xyz raises no edge at all, so its ops mark nothing.
                        T.Equal(10L, rig.Bond.Stats.Fires, "with the cause list: every hit fires");
                        T.Equal(0L, rig.Bond.Stats.Suppressed, "with the cause list: nothing is cut");
                        T.Equal(10, rig.Lane(10, MiniSv.CanXyz), "ten grants");
                    }

                    // A real loop is cut exactly as before, in both modes.
                    Arm(rig, Rule("WHEN event Invisible starts THEN RevokeInvisible"));
                    Arm(rig, Rule("WHEN event Invisible ends THEN Invisible"));
                    rig.Frame();
                    long firesBefore = rig.Bond.Stats.Fires, cutBefore = rig.Bond.Stats.Suppressed;
                    rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 20));
                    rig.Frames(40);
                    T.Equal(3L, rig.Bond.Stats.Fires - firesBefore, "ping, pong, ping");
                    T.Equal(1L, rig.Bond.Stats.Suppressed - cutBefore, "the fourth hop is cut");

                    if (causes)
                    {
                        // And a loop's marks do not leak onto another rule of the same unit: unit 10 loops and is hit.
                        firesBefore = rig.Bond.Stats.Fires; cutBefore = rig.Bond.Stats.Suppressed;
                        rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 10));
                        for (int i = 0; i < 6; i++)
                        {
                            rig.InputEdges.Add(new Edge(EdgeKind.Input, Hit, 10));
                            rig.Frame();
                        }
                        rig.Frames(4);
                        T.Equal(3L + 6L, rig.Bond.Stats.Fires - firesBefore, "the loop's three hops, and all six hits");
                        T.Equal(1L, rig.Bond.Stats.Suppressed - cutBefore, "only the loop is cut");
                    }
                }
            }

            // A timed effect that ends inside the mark's window continues the chain; a longer one starts a new chain.
            foreach (int frames in new[] { 2, 3, 4, 20 })
            {
                using (Rig rig = new Rig(64, BondConfig.Default))
                {
                    rig.FillCauses();
                    ReactorDef pulse = Rule("WHEN event Invisible ends THEN Invisible for " + frames + " frames");
                    BondTables tables = rig.Tables;
                    LoopReport report = Loops.Check(new[] { pulse }, ref tables);
                    Arm(rig, pulse);
                    rig.Frame();
                    rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me, frames: 1), rig.Ctx(speaker: 5));
                    rig.Frames(200);
                    bool fast = frames < 4;
                    T.Equal(fast ? LoopKind.Fast : LoopKind.Slow, report.Loops[0].Kind, "a pulse of " + frames + " frames");
                    T.Equal(!fast, report.CapNeverCuts(3), "what the check promises");
                    if (fast) T.Check(rig.Bond.Stats.Suppressed > 0, "a fast pulse is cut: " + frames);
                    else T.Check(rig.Bond.Stats.Suppressed == 0 && rig.Bond.Stats.Fires >= 9, "a slow pulse goes on for ever, uncut: " + rig.Bond.Stats.Fires + " fires");
                }
            }
        }

        // ================================================================== the claim, under fuzz

        static readonly string[] Pool =
        {
            "WHEN input Hit THEN Rage for 30 frames",
            "WHEN input Hit IF Health < 50% of MaxHealth THEN Xyz for 20 frames",
            "WHEN input Jump THEN Vulnerable for 3 frames",
            "WHEN input Jump THEN Speed 500 for 10 frames",
            "WHEN input Jump IF Health > 20 THEN Hit 15",
            "WHEN event Raging starts THEN Speed 2000 for 60 frames",
            "WHEN event Raging starts THEN Invisible for 2 frames",
            "WHEN event Raging ends THEN Heal 5",
            "WHEN event LowHealth starts THEN Rage for 8 frames",
            "WHEN event LowHealth starts THEN Heal 80",
            "WHEN event LowHealth ends THEN Hit 10",
            "WHEN event LowHealth ends THEN Xyz for 3 frames AND Aura 5 for 9 frames",
            "WHEN event Invisible starts THEN RevokeInvisible",
            "WHEN event Invisible ends THEN Invisible",
            "WHEN event Invisible ends THEN Vulnerable for 2 frames",
            "WHEN event Invisible starts THEN Speed -100 for 5 frames",
            "WHEN event Vulnerable starts THEN Xyz for 5 frames",
            "WHEN event Vulnerable ends THEN Rage for 2 frames",
            "WHEN event Vulnerable ends THEN Hit 30",
            "WHEN event Raging starts ON unit 3 THEN Vulnerable for 6 frames",
            "WHEN event Vulnerable starts ON unit 4 THEN Rage for 6 frames",
            "WHEN event Raging ends ON template Grunt THEN Invisible for 12 frames",
            "WHEN event Raging starts THEN Vulnerable for 2 frames",
            "WHEN event Vulnerable starts THEN Invisible for 1 frames",
            "WHEN event Raging ends THEN Rage for 3 frames",
            "WHEN event Invisible starts THEN Rage for 2 frames",
            "WHEN event Vulnerable starts THEN RevokeAny",
        };

        /// <summary>Records which edges the ops of a frame can raise on each unit, then passes the op on.</summary>
        struct CauseSink : IOpSink
        {
            public SvSink Inner;
            public ulong[] Marks;
            public VerbRow* Verbs;
            public ulong Wide;

            ulong Of(ref BondOp op) { return op.Verb < Rig.VerbCount ? Verbs[op.Verb].Causes | Verbs[op.Verb].CausesAtClose : ulong.MaxValue; }

            public void Op(ref BondOp op)
            {
                if (op.Target < (uint)Marks.Length) Marks[op.Target] |= Of(ref op);
                Inner.Op(ref op);
            }

            public void MaskedOp(ref BondOp op, ulong* words, int chunkCount)
            {
                Wide |= Of(ref op);
                Inner.MaskedOp(ref op, words, chunkCount);
            }
        }

        static Edge[] edgeBuffer = new Edge[4096], edgeScratch = new Edge[4096];

        /// <summary>One frame like Rig.Frame, and a check that the toy cause list explains every edge the world reports.</summary>
        static void CheckedFrame(Rig rig, ulong[] marks)
        {
            Array.Clear(marks, 0, marks.Length);
            CauseSink sink = default;
            sink.Inner = new SvSink(rig.World); sink.Marks = marks; sink.Verbs = rig.Verb(0);
            if (rig.Bond.Apply(rig.World.Frame, ref sink) != FrameResult.Ok) throw new InvalidOperationException("Apply");
            uint ran = rig.World.Frame;
            rig.World.Step();
            BondTables tables = rig.Tables;
            int n = rig.World.EdgeCount;
            for (int i = 0; i < n; i++)
            {
                Edge e = rig.World.Edges[i];
                T.Check(((marks[e.Slot] | sink.Wide) & RuleForm.EdgeBit(ref tables, e.Kind, e.Id)) != 0,
                        "the world raised " + e.Kind + " " + e.Id + " on unit " + e.Slot + ", and no cause row explains it");
            }
            Array.Copy(rig.World.Edges, edgeBuffer, n);
            foreach (Edge e in rig.InputEdges) edgeBuffer[n++] = e;
            rig.InputEdges.Clear();
            fixed (Edge* e = edgeBuffer)
            fixed (Edge* scratch = edgeScratch)
            {
                Edges.Sort(e, n, scratch);
                SvReader reader = new SvReader(rig.World);
                if (rig.Bond.Observe(ran, e, n, ref reader) != FrameResult.Ok) throw new InvalidOperationException("Observe");
            }
        }

        /// <summary>The commands of one frame of a storm: a pure function of (seed, frame).</summary>
        static void StormSay(Rig rig, ulong seed, uint frame)
        {
            Rng rng = new Rng(seed * 1000003 + frame);
            int count = rng.Below(3);
            for (int i = 0; i < count; i++)
            {
                uint unit = (uint)rng.Below(8);
                switch (rng.Below(7))
                {
                    case 0: rig.SayTo(Rig.Script, Rig.VHit, unit, amount: rng.Range(5, 45)); break;
                    case 1: rig.SayTo(Rig.Script, Rig.VHeal, unit, amount: rng.Range(5, 60)); break;
                    case 2: rig.SayTo(Rig.Script, Rig.VInvisible, unit, frames: new[] { 0, 1, 3, 10 }[rng.Below(4)]); break;
                    case 3: rig.SayTo(Rig.Script, Rig.VVulnerable, unit, frames: rng.Range(1, 12)); break;
                    case 4: rig.SayTo(Rig.Script, Rig.VRage, unit, frames: rng.Range(1, 12)); break;
                    case 5: rig.SayTo(Rig.Script, Rig.VRevokeInvisible, unit); break;
                    default: rig.SayTo(Rig.Script, Rig.VSpeed, unit, amount: rng.Range(-500, 500), frames: rng.Range(1, 9)); break;
                }
            }
        }

        /// <summary>The input edges of one frame of a storm: also a pure function of (seed, frame).</summary>
        static void StormEdges(Rig rig, ulong seed, uint frame)
        {
            Rng rng = new Rng(seed * 7919 + frame * 31 + 5);
            int count = rng.Below(4);
            for (int i = 0; i < count; i++) rig.InputEdges.Add(new Edge(EdgeKind.Input, (ushort)rng.Below(2), (uint)rng.Below(8)));
        }

        static ReactorDef[] PickRules(ref Rng rng, int most)
        {
            int n = 1 + rng.Below(most);
            var chosen = new List<int>();
            while (chosen.Count < n) { int k = rng.Below(Pool.Length); if (!chosen.Contains(k)) chosen.Add(k); }
            ReactorDef[] rules = new ReactorDef[n];
            for (int i = 0; i < n; i++) rules[i] = Rule(Pool[chosen[i]]);
            return rules;
        }

        /// <summary>
        /// The claim: when Loops.Check says the cap never cuts a rule set, it never does, whatever happens
        /// in the game. 400 random rule sets, each under 150 frames of random hits, heals, flags and inputs
        /// on 8 units. The same run checks the toy world's cause list, which the claim rests on.
        /// </summary>
        public static void A_proven_rule_set_is_never_cut()
        {
            T.Begin("proven rule sets");
            ulong[] marks = new ulong[32];
            int proven = 0, unproven = 0, cut = 0, deep = 0;
            long provenFires = 0;
            for (ulong seed = 0; seed < 400; seed++)
            {
                Rng rng = new Rng(seed + 99);
                ReactorDef[] rules = PickRules(ref rng, 7);
                using (Rig rig = new Rig(32, BondConfig.Default))
                {
                    rig.FillCauses();
                    BondTables tables = rig.Tables;
                    LoopReport report = Loops.Check(rules, ref tables);
                    foreach (ReactorDef rule in rules) Arm(rig, rule);
                    for (uint f = 0; f < 150; f++)
                    {
                        StormSay(rig, seed, f);
                        StormEdges(rig, seed, f);
                        CheckedFrame(rig, marks);
                    }
                    if (report.CapNeverCuts(3))
                    {
                        proven++;
                        provenFires += rig.Bond.Stats.Fires;
                        if (report.LongestChain >= 2) deep++;
                        T.Equal(0L, rig.Bond.Stats.Suppressed, "seed " + seed + ": the check said never, and the cap cut a fire");
                    }
                    else
                    {
                        unproven++;
                        if (rig.Bond.Stats.Suppressed > 0) cut++;
                    }
                }
            }
            T.Check(proven > 80 && deep > 30 && unproven > 80 && cut > 40 && provenFires > 20000,
                    "coverage: " + proven + " proven sets (" + deep + " with chains), " + provenFires + " fires in them, " + unproven + " unproven, " + cut + " of those were cut");
            Console.WriteLine("        " + proven + " rule sets proven uncuttable fired " + provenFires.ToString("N0") + " times with 0 cuts; "
                              + cut + " of " + unproven + " unproven sets were cut");
        }

        /// <summary>The marks are a cache over the derived journal. A rewind must leave no trace in them.</summary>
        public static void Rewind_keeps_the_marks_exact()
        {
            T.Begin("marks under rewind");
            int cutRuns = 0, rewinds = 0;
            for (ulong seed = 0; seed < 60; seed++)
            {
                Rng pick = new Rng(seed + 5000);
                ReactorDef[] rules = PickRules(ref pick, 7);
                if (seed % 2 == 0)      // half of the runs carry a loop for certain, so the cap is at work
                {
                    Array.Resize(ref rules, rules.Length + 2);
                    rules[rules.Length - 2] = Rule("WHEN event Raging starts THEN Vulnerable for 2 frames");
                    rules[rules.Length - 1] = Rule("WHEN event Vulnerable ends THEN Rage for 2 frames");
                }
                const int Frames = 220;
                ulong[] straight = new ulong[Frames + 1];
                using (Rig a = new Rig(32, BondConfig.Default))
                {
                    a.FillCauses();
                    foreach (ReactorDef rule in rules) Arm(a, rule);
                    for (uint f = 0; f < Frames; f++)
                    {
                        StormSay(a, seed, f);
                        StormEdges(a, seed, f);
                        a.Frame();
                        straight[f + 1] = a.Digest();
                    }
                    if (a.Bond.Stats.Suppressed > 0) cutRuns++;
                }
                using (Rig b = new Rig(32, BondConfig.Default))
                {
                    b.FillCauses();
                    foreach (ReactorDef rule in rules) Arm(b, rule);
                    Rng rng = new Rng(seed + 31);
                    uint f = 0, said = 0, high = 0;
                    while (f < Frames)
                    {
                        if (f >= said) { StormSay(b, seed, f); said = f + 1; }      // a command is said once; it stays in the journal
                        StormEdges(b, seed, f);                                    // the host's own inputs are replayed by the host
                        b.Frame();
                        f++;
                        if (f > high) high = f;
                        T.Equal(straight[f], b.Digest(), "seed " + seed + ", frame " + f + ": not the same after a rewind");
                        if (!rng.Chance(8)) continue;
                        uint back = (uint)rng.Range(1, 14);
                        if (back > f || high - (f - back) > 60) continue;
                        if (!b.Rewind(f - back)) throw new InvalidOperationException("rewind refused");
                        f -= back;
                        rewinds++;
                    }
                }
            }
            T.Check(cutRuns > 15 && rewinds > 400, "coverage: " + cutRuns + " runs where the cap was at work, " + rewinds + " rewinds");
        }

        /// <summary>Building, checking, writing and parsing a rule allocate nothing: they may run in a live game.</summary>
        public static void Rule_code_allocates_nothing()
        {
            T.Begin("rules allocate nothing");
            using (Rig rig = new Rig(64, BondConfig.Default))
            {
                rig.FillCauses();
                BondTables tables = rig.Tables;
                ToyNames names = default;
                byte[] buffer = new byte[512];
                Arm(rig, Rule("WHEN event Raging starts THEN Speed 2000 for 60 frames"));
                long total = 0;
                ulong sum = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 2000; i++)
                    {
                        RuleDraft draft = default;
                        draft.When(EdgeKind.Input, (ushort)(i & 1));
                        draft.IfPercent(MiniSv.Health, Cmp.Lt, 20 + (i & 7), MiniSv.MaxHealth);
                        draft.IfHas(MiniSv.Rage);
                        draft.Then(Rig.VRage);
                        draft.HoldAs(Hold.Frames, 30);
                        RuleSet set;
                        if (draft.Build(ref tables, out set) != RuleReason.None) throw new InvalidOperationException("build");
                        TextResult w = RuleText.Write(ref set.On, buffer, ref names);
                        ReactorDef parsed;
                        TextResult p = RuleText.Parse(new ReadOnlySpan<byte>(buffer, 0, w.Position), ref names, out parsed);
                        if (!w.Ok || !p.Ok || !RuleForm.Same(ref parsed, ref set.On)) throw new InvalidOperationException("text");
                        sum += RuleForm.Hash(ref parsed);
                        sum += (ulong)RuleForm.ChainWith(rig.Bond.Reactors, ref parsed, ref tables, 4);
                        sum += (ulong)RuleForm.Find(rig.Bond.Reactors, ref parsed);
                    }
                    total = GC.GetAllocatedBytesForCurrentThread() - before;      // the second pass is the warm one
                }
                T.Equal(0L, total, "bytes allocated by 2,000 rounds of build, write, parse, hash, chain test, lookup");
                T.Check(sum != 0, "the work was done");
            }
        }
    }
}
