using System;
using System.Collections.Generic;
using System.Diagnostics;
using Bond.Author;

namespace Bond.Tests
{
    /// <summary>
    /// Timings. They are indicative: one machine, one run. The point is the shape (what grows with what),
    /// not the last digit. Run with:  dotnet run -c Release --project tests/Bond.Tests -- bench
    /// </summary>
    static unsafe class Bench
    {
        struct CountSink : IOpSink
        {
            public long Ops, Targets;
            public void Op(ref BondOp op) { Ops++; Targets++; }
            public void MaskedOp(ref BondOp op, ulong* words, int chunkCount)
            {
                Ops++;
                CountVisitor v = default;
                Targets += ChunkMask.ForEach(words, chunkCount, ref v);
            }
        }

        struct CountVisitor : ISlotVisitor
        {
            public long Sum;
            public void Visit(uint slot) { Sum += slot; }
        }

        struct FlatReader : IStateReader
        {
            public int Read(uint slot, ushort lane) { return lane == MiniSv.MaxHealth ? 100 : (int)(slot % 100); }
            public bool Level(uint slot, ushort eventId) { return (slot & 1) != 0; }
            public int TemplateOf(uint slot) { return (int)(slot / 64 % 3); }
        }

        static double Best(int repeats, Func<long> body, out long units)
        {
            double best = double.MaxValue;
            units = 0;
            for (int i = 0; i < repeats; i++)
            {
                Stopwatch w = Stopwatch.StartNew();
                units = body();
                w.Stop();
                best = Math.Min(best, w.Elapsed.TotalMilliseconds * 1e6 / Math.Max(1, units));
            }
            return best;
        }

        static void Line(string what, double nanosPerUnit, string unit, string note = "")
        {
            string value = nanosPerUnit >= 1e6 ? (nanosPerUnit / 1e6).ToString("0.00") + " ms" : nanosPerUnit >= 1e3 ? (nanosPerUnit / 1e3).ToString("0.00") + " us" : nanosPerUnit.ToString("0.0") + " ns";
            Console.WriteLine("  " + what.PadRight(58) + value.PadLeft(11) + " per " + unit + (note.Length > 0 ? "   " + note : ""));
        }

        public static void Run()
        {
            Console.WriteLine("bench (.NET " + Environment.Version + ", " + Environment.ProcessorCount + " logical cores, single thread)");
            long units;

            // ---- idle
            BondConfig config = BondConfig.Default;
            using (Rig rig = new Rig(64, config))
            {
                BondLoop bond = rig.Bond;
                CountSink sink = default;
                FlatReader reader = default;
                uint frame = 0;
                Edge* edges = stackalloc Edge[1];
                Line("idle frame: Apply + Observe, nothing to do", Best(5, () =>
                {
                    for (int i = 0; i < 2000000; i++) { bond.Apply(frame, ref sink); bond.Observe(frame, edges, 0, ref reader); frame++; }
                    return 2000000;
                }, out units), "frame");
            }

            // ---- one command end to end
            using (Rig rig = new Rig(4096, config))
            {
                BondLoop bond = rig.Bond;
                CountSink sink = default;
                uint frame = 0;
                Line("command: Admit + journal + Apply (timed stat grant)", Best(5, () =>
                {
                    const int perFrame = 64, frames = 4000;
                    for (int f = 0; f < frames; f++)
                    {
                        for (int i = 0; i < perFrame; i++)
                        {
                            BondCommand cmd = Rig.Cmd(Rig.VSpeed, Who.MyTarget, 2000, 20);
                            BondContext ctx = BondContext.Empty(frame);
                            ctx.Target = (uint)((f * 31 + i * 7) & 4095);
                            bond.Admit(ref cmd, ref ctx, Rig.Script, 10000, frame);
                        }
                        bond.Apply(frame, ref sink);
                        frame++;
                    }
                    return (long)perFrame * frames;
                }, out units), "command", "includes opening the grant and its expiry 20 frames later");
                Line("command: Admit + journal + Apply (one record)", Best(5, () =>
                {
                    const int perFrame = 64, frames = 4000;
                    for (int f = 0; f < frames; f++)
                    {
                        for (int i = 0; i < perFrame; i++)
                        {
                            BondCommand cmd = Rig.Cmd(Rig.VHit, Who.MyTarget, 10);
                            BondContext ctx = BondContext.Empty(frame);
                            ctx.Target = (uint)((f * 31 + i * 7) & 4095);
                            bond.Admit(ref cmd, ref ctx, Rig.Script, 10000, frame);
                        }
                        bond.Apply(frame, ref sink);
                        frame++;
                    }
                    return (long)perFrame * frames;
                }, out units), "command");
            }

            // ---- reactors
            config = BondConfig.Default;
            config.MaxDerivedPerFrame = 1 << 16;
            config.DerivedOps = 1 << 18;
            config.Grants = 1 << 16;
            const int edgeCount = 100000;
            Edge[] edgeArray = new Edge[edgeCount];
            using (Rig rig = new Rig(64, config))
            {
                BondLoop bond = rig.Bond;
                // 32 reactors on 32 different events. None ever passes its condition (health is never above 1000).
                for (ushort ev = 0; ev < 32; ev++)
                {
                    ReactorDef def = default;
                    def.Edge = EdgeKind.EventEnter; def.EdgeId = ev;
                    def.CondCount = 2; def.C0 = Cond.Ratio(MiniSv.Health, Cmp.Lt, 20, 100, MiniSv.MaxHealth); def.C1 = Cond.Value(MiniSv.Health, Cmp.Gt, 1000);
                    def.EffectCount = 1; def.E0 = new Effect(Rig.VHeal, amount: 1);
                    int id = bond.DefineReactor(ref def);
                    BondCommand arm = Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)id);
                    BondContext none = BondContext.Empty(0);
                    bond.Admit(ref arm, ref none, Rig.Designer, 10000, 0);
                }
                CountSink sink = default;
                FlatReader reader = default;
                uint frame = 0;
                bond.Apply(frame, ref sink);
                fixed (Edge* edges = edgeArray)
                {
                    Edge* e = edges;
                    for (int i = 0; i < edgeCount; i++) e[i] = new Edge(EdgeKind.AreaEnter, (ushort)(i & 31), (uint)i);
                    Line("edge of a kind nobody listens to", Best(7, () =>
                    {
                        bond.Observe(frame, e, edgeCount, ref reader); frame++; bond.Apply(frame, ref sink);
                        return edgeCount;
                    }, out units), "edge");
                    for (int i = 0; i < edgeCount; i++) e[i] = new Edge(EdgeKind.EventEnter, (ushort)(100 + (i & 31)), (uint)i);
                    Line("edge of a listened kind, no reactor on that id", Best(7, () =>
                    {
                        bond.Observe(frame, e, edgeCount, ref reader); frame++; bond.Apply(frame, ref sink);
                        return edgeCount;
                    }, out units), "edge");
                    for (int i = 0; i < edgeCount; i++) e[i] = new Edge(EdgeKind.EventEnter, (ushort)(i & 31), (uint)i);
                    Line("edge with a reactor: class + 2 conditions, no fire", Best(7, () =>
                    {
                        bond.Observe(frame, e, edgeCount, ref reader); frame++; bond.Apply(frame, ref sink);
                        return edgeCount;
                    }, out units), "edge");
                }
            }
            config.MaxDerivedPerFrame = 1 << 18;
            config.DerivedOps = 1 << 19;
            using (Rig rig = new Rig(64, config))
            {
                BondLoop bond = rig.Bond;
                ReactorDef def = default;
                def.Edge = EdgeKind.Input; def.EdgeId = 1;
                def.CondCount = 1; def.C0 = Cond.Ratio(MiniSv.Health, Cmp.Lt, 200, 100, MiniSv.MaxHealth);     // always true here
                def.EffectCount = 1; def.E0 = new Effect(Rig.VHeal, amount: 1);
                int id = bond.DefineReactor(ref def);
                BondCommand arm = Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)id);
                BondContext none = BondContext.Empty(0);
                bond.Admit(ref arm, ref none, Rig.Designer, 10000, 0);
                CountSink sink = default;
                FlatReader reader = default;
                uint frame = 0;
                bond.Apply(frame, ref sink);
                fixed (Edge* edges = edgeArray)
                {
                    Edge* e = edges;
                    for (int i = 0; i < edgeCount; i++) e[i] = new Edge(EdgeKind.Input, 1, (uint)i);
                    Line("edge that fires: lower one verb, journal it, apply it", Best(7, () =>
                    {
                        bond.Observe(frame, e, edgeCount, ref reader); frame++; bond.Apply(frame, ref sink);
                        return edgeCount;
                    }, out units), "fire");
                    T.Begin("bench");
                    T.Check(bond.Stats.Fires >= edgeCount && bond.Stats.DerivedDropped == 0, "every edge fired");
                }
            }

            // ---- masks at a million entities
            const int entities = 1 << 20, words = entities / 64;
            ulong* a = (ulong*)Mem.Alloc(words * 8), b = (ulong*)Mem.Alloc(words * 8), d = (ulong*)Mem.Alloc(words * 8);
            Rng rng = new Rng(1);
            for (int i = 0; i < words; i++) { a[i] = rng.Next(); b[i] = rng.Next() | rng.Next(); }
            long sum = 0;
            Line("set algebra over 1,048,576 entities: AND of two sets", Best(20, () => { ChunkMask.And(d, a, b, words); return 1; }, out units), "pass", "16,384 words");
            Line("count the members of a set of 1,048,576", Best(20, () => { sum += ChunkMask.Count(d, words); return 1; }, out units), "pass");
            ChunkMask.Fill(d, words);
            Line("visit every member in slot order (all 1,048,576 set)", Best(10, () => { CountVisitor v = default; return ChunkMask.ForEach(d, words, ref v); }, out units), "member");
            Line("visit every member in slot order (half set, random)", Best(10, () => { CountVisitor v = default; return ChunkMask.ForEach(a, words, ref v); }, out units), "member");

            config = BondConfig.Default;
            config.Masks = 2; config.ChunkCount = words; config.MaxOpsPerFrame = entities * 2;
            using (Rig rig = new Rig(64, config))
            {
                BondLoop bond = rig.Bond;
                ushort set = bond.Masks.Acquire();
                ChunkMask.Fill(bond.Masks.Words(set), words);
                CountSink sink = default;
                uint frame = 0;
                double perCommand = Best(5, () =>
                {
                    BondCommand cmd = Rig.Cmd(Rig.VHit, Who.Set, 10);
                    BondContext ctx = BondContext.Empty(frame);
                    ctx.SetMask = set;
                    bond.Admit(ref cmd, ref ctx, Rig.Script, 10000, frame);
                    bond.Apply(frame, ref sink);
                    frame++;
                    return 1;
                }, out units);
                Line("one command on 1,048,576 units: admit, journal, expand", perCommand, "command", "the journal holds 1 op; the sink is a counter");
                T.Check(sink.Targets >= entities, "the sink saw a million targets");
            }
            Mem.Free(a); Mem.Free(b); Mem.Free(d);

            // ---- rewind
            config = BondConfig.Default;
            config.Grants = 1 << 15;
            using (Rig rig = new Rig(4096, config))
            {
                BondLoop bond = rig.Bond;
                CountSink sink = default;
                uint frame = 0;
                for (int f = 0; f < 40; f++)
                {
                    for (int i = 0; i < 250; i++)
                    {
                        BondCommand cmd = Rig.Cmd(Rig.VSpeed, Who.MyTarget, 2000, 300);
                        BondContext ctx = BondContext.Empty(frame);
                        ctx.Target = (uint)((f * 31 + i * 7) & 4095);
                        bond.Admit(ref cmd, ref ctx, Rig.Script, 10000, frame);
                    }
                    bond.Apply(frame, ref sink);
                    frame++;
                }
                double best = double.MaxValue;
                for (int round = 0; round < 6; round++)
                {
                    Stopwatch w = Stopwatch.StartNew();
                    bond.Rewind(frame - 10);
                    w.Stop();
                    best = Math.Min(best, w.Elapsed.TotalMilliseconds * 1e6);
                    for (uint f = frame - 10; f < frame; f++) bond.Apply(f, ref sink);      // run them again
                }
                Line("rewind 10 frames with 10,000 live grants", best, "rewind", "2,500 of them were born in those 10 frames");
            }

            // ---- the static checker
            Domain domain = new Domain(4).Set(0, 0, 1000000).Set(1, 1, 1000000).Set(2, 0, 1);
            Atom[] below20 = { Atom.Ratio(0, Rel.Lt, 20, 100, 1), Atom.Const(2, Rel.Gt, 0) };
            Atom[] above50 = { Atom.Ratio(0, Rel.Gt, 50, 100, 1) };
            Atom[] below30 = { Atom.Ratio(0, Rel.Lt, 30, 100, 1) };
            Line("static check: can two rules both fire? (authoring time)", Best(5, () =>
            {
                for (int i = 0; i < 2000; i++) { Conditions.Overlap(below20, above50, domain); Conditions.Implies(below20, below30, domain); }
                return 4000;
            }, out units), "check", "BigInteger, managed: never on the frame path");

            // ---- rules: said, built, read back, checked
            using (Rig rig = new Rig(64, config))
            {
                rig.FillCauses();
                BondTables tables = rig.Tables;
                ToyNames names = default;
                byte[] text = new byte[512];
                RuleSet set = default;
                Line("rule: four clauses to a canonical definition", Best(5, () =>
                {
                    for (int i = 0; i < 200000; i++)
                    {
                        RuleDraft draft = default;
                        draft.When(EdgeKind.Input, 0);
                        draft.IfPercent(MiniSv.Health, Cmp.Lt, 20, MiniSv.MaxHealth);
                        draft.IfHas(MiniSv.Rage);
                        draft.Then(Rig.VXyz, frames: 30);
                        draft.Build(ref tables, out set);
                    }
                    return 200000;
                }, out units), "rule", "checked against the verb table, sorted, reduced, hashed");
                int length = 0;
                Line("rule: write the read-back text", Best(5, () =>
                {
                    for (int i = 0; i < 200000; i++) length = RuleText.Write(ref set.On, text, ref names).Position;
                    return 200000;
                }, out units), "rule", length + " bytes");
                ReactorDef parsed = default;
                Line("rule: parse the text back", Best(5, () =>
                {
                    for (int i = 0; i < 200000; i++) RuleText.Parse(new ReadOnlySpan<byte>(text, 0, length), ref names, out parsed);
                    return 200000;
                }, out units), "rule", "names are looked up by a linear scan in this test");

                // 200 stored rules: 100 that start rage, 100 that react to rage. Every one of the first feeds every one of the second.
                ReactorDef[] many = new ReactorDef[200];
                for (int i = 0; i < 200; i++)
                {
                    ReactorDef rule = default;
                    rule.EffectCount = 1;
                    if (i < 100) { rule.Edge = EdgeKind.Input; rule.EdgeId = (ushort)(100 + i); rule.E0 = new Effect(Rig.VRage, frames: 30); }
                    else { rule.Edge = EdgeKind.EventEnter; rule.EdgeId = MiniSv.EvRaging; rule.Class = ClassKind.Unit; rule.ClassArg = (uint)i; rule.E0 = new Effect(Rig.VXyz); }
                    many[i] = rule;
                    rig.Bond.DefineReactor(ref rule);
                }
                ReactorDef one = many[0];
                one.EdgeId = 999;
                int chain = 0;
                Line("rule: may it be added? chain test against 200 rules", Best(5, () =>
                {
                    for (int i = 0; i < 200; i++) chain = rig.Bond.ChainWith(ref one);
                    return 200;
                }, out units), "test", "answer: a chain of " + chain + "; 10,000 hops exist among the stored rules");
                LoopReport report = null;
                Line("loop report for the 200 rules (authoring time)", Best(5, () =>
                {
                    report = Loops.Check(many, ref tables);
                    return 1;
                }, out units), "report", report == null ? "" : report.Loops.Count + " loops, longest chain " + report.LongestChain);
            }
            if (sum < 0) Console.WriteLine(sum);
        }
    }
}
