using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Author;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using Xunit.Abstractions;
using SvHostOptions = Sv.Host.HostOptions;
using Ref = Sv.Rules.Reference;

namespace Bond.Integration.Tests
{
    /// <summary>
    /// Every test case that <c>RuleChecks.Scenarios</c> makes for a rule, played through a real sv world
    /// (the compiled Lego pack) and a live BondLoop. The case's values are written into sv's lanes and
    /// event bits, the trigger edge goes through <c>Observe</c>, Bond reads the conditions back through
    /// <c>SvStateReader</c>, and the effect has to land in sv (Power goes up) exactly when the case says
    /// the rule fires. This checks what the plain-array check in Bond.Tests cannot: that names resolve to
    /// sv's lanes and events, that Bond reads sv's values the way sv stores them, and that a fire reaches
    /// sv through Apply.
    /// Every case is then played a second time through sv's reference interpreter (<c>Sv.Rules.Reference</c>,
    /// the oracle sv's own diff tests check the compiled world against): Bond reads the reference state
    /// through <see cref="RefStateReader"/>, its ops become the interpreter's stat ops, and the fire and the
    /// Power change have to agree with the case there too.
    /// </summary>
    public unsafe class RuleScenarioRunnerTests
    {
        readonly ITestOutputHelper output;
        public RuleScenarioRunnerTests(ITestOutputHelper output) { this.output = output; }

        /// <summary>
        /// The playground's preset rules (packages/com.bond.unity BondPresetLibrary and the package
        /// README), with the trigger and the conditions kept as written. The Lego pack has no arena verbs
        /// and inputs, so: input Hit is HitButton, the effect verbs (Thorns, Shield, Nuke) are boost_power
        /// with the same amount and duration, and the arena-only event Shielded is Stunned. The last rule
        /// adds an event-level condition, which the presets do not use.
        /// </summary>
        public static readonly string[] Rules =
        {
            "WHEN input HitButton THEN boost_power 35 for 180 frames",                                   // Reactive Thorns
            "WHEN event LowHealth starts IF Shield = 0 THEN boost_power 80 for 45 frames",              // Low-HP Shield
            "WHEN event LowHealth starts THEN boost_power 80 for 30 frames",                             // Loop Trap, first rule
            "WHEN event Stunned starts THEN boost_power 25",                                             // Loop Trap, second rule
            "WHEN input HitButton IF Health < 50% of MaxHealth THEN boost_power 80 for 60 frames",        // README example
            "WHEN input HitButton IF Health < 20% of MaxHealth AND Shield > 5 AND not in Stunned THEN boost_power 12 for 8 frames",
            "WHEN event LowHealth starts IF Health > 5% of MaxHealth THEN heal 20",                       // Second Wind (bakes to an sv row)
        };

        [Fact]
        public void EveryGeneratedCaseOfThePresetRulesFiresOrNotInTheSvWorld()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            var cfg = Bond.Gen.BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var names = new global::Bond.Gen.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);

            int total = 0, fires = 0;
            foreach (string text in Rules)
            {
                ReactorDef def;
                TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out def);
                Assert.True(parsed.Ok, text + ": " + parsed.Error + " at byte " + parsed.Position);
                RunCases(text, ref def, plan, pack, live, ref total, ref fires);
            }
            output.WriteLine(total + " cases, " + fires + " fire");
            // The generator is deterministic: the seven rules give 19 cases, 13 that fire and 6 that do not.
            Assert.Equal(19, total);
            Assert.Equal(13, fires);
        }

        /// <summary>
        /// The same rules, arriving as rows of the pack's rules.bond.json instead of text (issue #10). Each row
        /// builds the same definition as its text (same RuleForm.Hash) and plays the same cases.
        /// </summary>
        [Fact]
        public void EveryGeneratedCaseOfTheRuleRowsFiresOrNotInTheSvWorld()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            var cfg = Bond.Gen.BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            var names = new global::Bond.Gen.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            var tables = live.Tables;
            List<Bond.Gen.BondRuleRows.Loaded> rows = Bond.Gen.BondRuleRows.Load(TestArenaHelper.BuildLegoRulesJson(), ref names, ref tables);
            Assert.Equal(Rules.Length, rows.Count);

            int total = 0, fires = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                Assert.True(rows[i].Ok, rows[i].Name + ": " + rows[i].Reason + " " + rows[i].Error);
                Assert.Equal(1, rows[i].Rule.Count);
                ReactorDef def = rows[i].Rule.On;
                Assert.True(RuleText.Parse(Encoding.UTF8.GetBytes(Rules[i]), ref names, out ReactorDef fromText).Ok);
                Assert.Equal(RuleForm.Hash(ref fromText), RuleForm.Hash(ref def));
                RunCases("row " + rows[i].Name, ref def, plan, pack, live, ref total, ref fires);
            }
            output.WriteLine(total + " cases, " + fires + " fire");
            Assert.Equal(19, total);
            Assert.Equal(13, fires);
        }

        void RunCases(string label, ref ReactorDef def, Sv.Rules.PackPlan plan, HostPack pack, global::Bond.Gen.LiveBondTables live, ref int total, ref int fires)
        {
            RuleVars vars = new RuleVars();
            vars.LaneRange = lane =>
                lane == (ushort)Intrinsic.Health ? (0, 100000) :
                lane == (ushort)Stat.MaxHealth ? (1, 100000) :
                lane == (ushort)Intrinsic.Shield ? (0, 100000) : ((long, long)?)null;
            Truth canFire; List<int> idle; int unknown;
            List<Scenario> cases = RuleChecks.Scenarios(def, vars, out canFire, out idle, out unknown);
            Assert.Equal(Truth.True, canFire);
            Assert.Equal(0, unknown);
            Assert.True(vars.UnitVar < 0 && vars.TemplateVar < 0, label + ": unit and template conditions are not covered by this runner");
            // A rule with n conditions gets a firing case plus, per condition, a case just outside it.
            Assert.True(cases.Count >= 1 + def.CondCount - idle.Count, label + ": " + cases.Count + " cases");

            foreach (Scenario s in cases)
            {
                bool fired = Play(pack, live, ref def, vars, s, out string state);
                output.WriteLine((s.Fires ? "fires    " : "no fire  ") + label + "  [" + state + "]");
                Assert.True(fired == s.Fires, label + ": case for condition " + s.Condition + " expected "
                    + (s.Fires ? "a fire" : "no fire") + " with " + state);
                bool refFired = PlayReference(plan, live, ref def, vars, s);
                Assert.True(refFired == s.Fires, label + ": in the reference interpreter, case for condition " + s.Condition
                    + " expected " + (s.Fires ? "a fire" : "no fire") + " with " + state);
                total++;
                if (s.Fires) fires++;
            }
        }

        /// <summary>One case in a fresh world: arm the rule, write the case into sv, send the trigger, see if Power moved.</summary>
        static bool Play(HostPack pack, global::Bond.Gen.LiveBondTables live, ref ReactorDef def, RuleVars vars, Scenario s, out string state)
        {
            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            var bond = BondLoop.Create(bondCfg, live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                int unit = loop.Spawn(0);
                int reactor = bond.DefineReactor(ref def);
                Assert.True(reactor >= 0, "DefineReactor refused the rule");

                var ctx = BondContext.Empty(0);
                ctx.Speaker = (uint)unit;
                ctx.Target = (uint)unit;
                var arm = new BondCommand { Verb = (ushort)live.VerbIndex("arm_reactor"), Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)reactor };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref ctx, 0, 10000, 0).Verdict);

                Edge* edges = stackalloc Edge[1];
                var reader = new Sv.Bond.SvStateReader<HostKernels>(loop);
                Frame(bond, loop, 0, edges, 0, ref reader);

                // Frame 1: sv steps, then the case's values go into sv's lanes and event bits, then the trigger.
                var sink = new Sv.Bond.SvBondSink<HostKernels, NoHostOpHandler>(loop, default);
                bond.Apply(1, ref sink);
                loop.Step();
                var sb = new StringBuilder();
                for (ushort lane = 0; lane < 64; lane++)
                {
                    if (!vars.HasLane(lane, out int v)) continue;
                    Assert.True(loop.World.Write(unit, lane, (int)s.Values[v]), "sv refused a write to lane " + lane);
                    sb.Append(LaneName(lane)).Append('=').Append(s.Values[v]).Append(' ');
                }
                for (int evi = 0; evi <= ushort.MaxValue; evi++)
                {
                    ushort ev = (ushort)evi;
                    if (!vars.HasEvent(ev, out int v)) continue;
                    Assert.True(loop.World.WriteLevel(unit, ev, s.Values[v] != 0), "sv refused event " + ev);
                    sb.Append("event").Append(ev).Append('=').Append(s.Values[v] != 0 ? "on " : "off ");
                }
                state = sb.ToString().TrimEnd();
                bool heals = def.E0.Verb == (ushort)live.VerbIndex("heal");
                int measured = heals ? (int)Intrinsic.Health : (int)Stat.Power;
                int before = loop.Read(unit, measured);
                long firesBefore = bond.Stats.Fires;
                edges[0] = new Edge(def.Edge, def.EdgeId, (uint)unit);
                Assert.Equal(FrameResult.Ok, bond.Observe(1, edges, 1, ref reader));
                bool fired = bond.Stats.Fires > firesBefore;

                for (uint f = 2; f < 5; f++) Frame(bond, loop, f, edges, 0, ref reader);
                int after = loop.Read(unit, measured);
                int expected = Landed(heals, before, fired ? def.E0.Amount : 0, loop.Read(unit, (int)Stat.MaxHealth));
                Assert.True(after == expected, (heals ? "Health " : "Power ") + before + " -> " + after + " (expected " + expected + ") but the reactor " + (fired ? "fired" : "did not fire"));
                return fired;
            }
            finally
            {
                bond.Dispose();
            }
        }

        /// <summary>
        /// The same case in sv's reference interpreter: spawn the unit, arm the rule, write the case into the
        /// reference state, send the trigger, step the interpreter with Bond's ops, see if Power moved.
        /// </summary>
        static bool PlayReference(Sv.Rules.PackPlan plan, global::Bond.Gen.LiveBondTables live, ref ReactorDef def, RuleVars vars, Scenario s)
        {
            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            var bond = BondLoop.Create(bondCfg, live.Tables);
            try
            {
                var interpreter = new Ref.Interpreter(plan);
                var spawn = new Ref.FrameInputs();
                // The live world counts templates by position (loop.Spawn(0) is the first one); the
                // reference looks a template up by its pack id, so give it the first template's id.
                spawn.Spawn(0, plan.Schema.Templates[0].Id);
                var reader = new RefStateReader { State = interpreter.Step(interpreter.NewWorld(64), spawn).State };
                Assert.Equal(Ref.SlotStatus.Live, reader.State.Slots[0].Status);
                const uint unit = 0;

                int reactor = bond.DefineReactor(ref def);
                Assert.True(reactor >= 0, "DefineReactor refused the rule");
                var ctx = BondContext.Empty(0);
                ctx.Speaker = unit;
                ctx.Target = unit;
                var arm = new BondCommand { Verb = (ushort)live.VerbIndex("arm_reactor"), Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)reactor };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref ctx, 0, 10000, 0).Verdict);

                Edge* edges = stackalloc Edge[1];
                RefStep(bond, interpreter, 0, ref reader);
                Assert.Equal(FrameResult.Ok, bond.Observe(0, edges, 0, ref reader));

                // Frame 1: the interpreter steps, then the case's values go into the reference state, then the trigger.
                RefStep(bond, interpreter, 1, ref reader);
                var schema = plan.Schema;
                var entity = reader.State.Slots[unit];
                for (ushort lane = 0; lane < 64; lane++)
                {
                    if (!vars.HasLane(lane, out int v)) continue;
                    int at = schema.IndexOf(Sv.Rules.ValueClass.Intrinsic, lane);
                    if (at >= 0) { entity.Intrinsics[at] = (int)s.Values[v]; continue; }
                    at = schema.IndexOf(Sv.Rules.ValueClass.Stat, lane);
                    Assert.True(at >= 0, "lane " + lane + " is neither an intrinsic nor a stat in the reference schema");
                    entity.StatBase[at] = (int)s.Values[v];
                    entity.Stats[at] = (int)s.Values[v];
                }
                for (int evi = 0; evi <= ushort.MaxValue; evi++)
                {
                    if (!vars.HasEvent((ushort)evi, out int v)) continue;
                    int at = schema.IndexOf(Sv.Rules.ValueClass.Event, evi);
                    Assert.True(at >= 0, "event " + evi + " is not in the reference schema");
                    entity.Events[at] = s.Values[v] != 0;
                }
                bool heals = def.E0.Verb == (ushort)live.VerbIndex("heal");
                ushort measured = heals ? (ushort)Intrinsic.Health : (ushort)Stat.Power;
                int before = reader.Read(unit, measured);
                long firesBefore = bond.Stats.Fires;
                edges[0] = new Edge(def.Edge, def.EdgeId, unit);
                Assert.Equal(FrameResult.Ok, bond.Observe(1, edges, 1, ref reader));
                bool fired = bond.Stats.Fires > firesBefore;

                for (uint f = 2; f < 5; f++)
                {
                    RefStep(bond, interpreter, f, ref reader);
                    Assert.Equal(FrameResult.Ok, bond.Observe(f, edges, 0, ref reader));
                }
                int after = reader.Read(unit, measured);
                int expected = Landed(heals, before, fired ? def.E0.Amount : 0, reader.Read(unit, (ushort)Stat.MaxHealth));
                Assert.True(after == expected, "reference " + (heals ? "Health " : "Power ") + before + " -> " + after + " (expected " + expected + ") but the reactor " + (fired ? "fired" : "did not fire"));
                return fired;
            }
            finally
            {
                bond.Dispose();
            }
        }

        static int Landed(bool heals, int before, int amount, int maxHealth)
        {
            if (!heals) return before + amount;
            return Math.Max(0, Math.Min(before + amount, maxHealth));
        }

        /// <summary>Bond's ops for the frame become the interpreter's stat ops, then the interpreter steps.</summary>
        static void RefStep(BondLoop bond, Ref.Interpreter interpreter, uint frame, ref RefStateReader reader)
        {
            var inputs = new Ref.FrameInputs();
            var sink = new RefOpSink { Inputs = inputs, AnyStat = reader.State.Schema.Stats[0].Id };
            Assert.Equal(FrameResult.Ok, bond.Apply(frame, ref sink));
            var result = interpreter.Step(reader.State, inputs);
            Assert.Equal(0, result.Faults.StatOpFault);
            reader.State = result.State;
        }

        /// <summary>
        /// Bond's state reader over sv's reference state. A lane is an intrinsic or a stat id, an event id is
        /// the raised id; both are what the compiled world uses.
        /// </summary>
        struct RefStateReader : IStateReader
        {
            public Ref.RefState State;

            public int Read(uint slot, ushort lane) =>
                State.Schema.IndexOf(Sv.Rules.ValueClass.Intrinsic, lane) >= 0 ? State.Intrinsic((int)slot, lane) : State.Stat((int)slot, lane);

            public bool Level(uint slot, ushort eventId) => State.Event((int)slot, eventId);

            public int TemplateOf(uint slot) => State.IsSlot(slot) ? State.Slots[slot].Template : -1;
        }

        /// <summary>The reference twin of SvBondSink for single-target stat ops, with the same grant-to-source mapping.</summary>
        struct RefOpSink : IOpSink
        {
            public Ref.FrameInputs Inputs;
            public int AnyStat;

            public void Op(ref BondOp op)
            {
                long source = op.Kind == OpKind.Send ? 0 : Sv.Bond.SvBondSource.FromGrant(op.Grant);
                switch (op.Kind)
                {
                    case OpKind.StatAdd:
                        Inputs.StatOps.Add(new Ref.RefStatOp(Ref.StatOpKind.Add, (int)op.Target, op.A, source, (Sv.ShapeKind)op.Shape, op.Amount, (Sv.StatLayer)op.Layer));
                        break;
                    case OpKind.StatRemoveSource:
                        Inputs.StatOps.Add(new Ref.RefStatOp(Ref.StatOpKind.Remove, (int)op.Target, AnyStat, source, Sv.ShapeKind.Added, 0));
                        break;
                    case OpKind.Send:
                        Inputs.Send((int)op.Target, op.Source == BondIds.NoSlot ? Ref.RefRecord.NoSource : (int)op.Source, op.RecordKind, op.RecordChannel, op.Amount, op.B == 0 ? 1 : op.B);
                        break;
                    default:
                        throw new InvalidOperationException("the reference runner only plays stat grants, got " + op.Kind);
                }
            }

            public void MaskedOp(ref BondOp op, ulong* words, int chunkCount) =>
                throw new InvalidOperationException("the reference runner only plays single-target ops");
        }

        static void Frame(BondLoop bond, FrameLoop<HostKernels> loop, uint frame, Edge* edges, int count, ref Sv.Bond.SvStateReader<HostKernels> reader)
        {
            var sink = new Sv.Bond.SvBondSink<HostKernels, NoHostOpHandler>(loop, default);
            Assert.Equal(FrameResult.Ok, bond.Apply(frame, ref sink));
            loop.Step();
            Assert.Equal(FrameResult.Ok, bond.Observe(frame, edges, count, ref reader));
        }

        static string LaneName(ushort lane)
        {
            if (lane == (ushort)Intrinsic.Health) return "Health";
            if (lane == (ushort)Stat.MaxHealth) return "MaxHealth";
            if (lane == (ushort)Intrinsic.Shield) return "Shield";
            return "lane" + lane;
        }
    }
}
