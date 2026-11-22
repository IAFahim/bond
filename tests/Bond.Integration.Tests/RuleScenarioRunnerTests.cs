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
        };

        [Fact]
        public void EveryGeneratedCaseOfThePresetRulesFiresOrNotInTheSvWorld()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            var cfg = Bond.Gen.BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = TestArenaHelper.BuildLiveTables(plan, cfg);
            var names = new TestArenaHelper.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);

            int total = 0, fires = 0;
            foreach (string text in Rules)
            {
                ReactorDef def;
                TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out def);
                Assert.True(parsed.Ok, text + ": " + parsed.Error + " at byte " + parsed.Position);

                RuleVars vars = new RuleVars();
                vars.LaneRange = lane =>
                    lane == (ushort)Intrinsic.Health ? (0, 100000) :
                    lane == (ushort)Stat.MaxHealth ? (1, 100000) :
                    lane == (ushort)Intrinsic.Shield ? (0, 100000) : ((long, long)?)null;
                Truth canFire; List<int> idle; int unknown;
                List<Scenario> cases = RuleChecks.Scenarios(def, vars, out canFire, out idle, out unknown);
                Assert.Equal(Truth.True, canFire);
                Assert.Equal(0, unknown);
                Assert.True(vars.UnitVar < 0 && vars.TemplateVar < 0, text + ": unit and template conditions are not covered by this runner");
                // A rule with n conditions gets a firing case plus, per condition, a case just outside it.
                Assert.True(cases.Count >= 1 + def.CondCount - idle.Count, text + ": " + cases.Count + " cases");

                foreach (Scenario s in cases)
                {
                    bool fired = Play(pack, live, ref def, vars, s, out string state);
                    output.WriteLine((s.Fires ? "fires    " : "no fire  ") + text + "  [" + state + "]");
                    Assert.True(fired == s.Fires, text + ": case for condition " + s.Condition + " expected "
                        + (s.Fires ? "a fire" : "no fire") + " with " + state);
                    total++;
                    if (s.Fires) fires++;
                }
            }
            output.WriteLine(total + " cases, " + fires + " fire");
            // The generator is deterministic: the seven rules give 16 cases, 11 that fire and 5 that do not.
            Assert.Equal(16, total);
            Assert.Equal(11, fires);
        }

        /// <summary>One case in a fresh world: arm the rule, write the case into sv, send the trigger, see if Power moved.</summary>
        static bool Play(HostPack pack, TestArenaHelper.LiveBondTables live, ref ReactorDef def, RuleVars vars, Scenario s, out string state)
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
                int power = loop.Read(unit, (int)Stat.Power);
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
                long firesBefore = bond.Stats.Fires;
                edges[0] = new Edge(def.Edge, def.EdgeId, (uint)unit);
                Assert.Equal(FrameResult.Ok, bond.Observe(1, edges, 1, ref reader));
                bool fired = bond.Stats.Fires > firesBefore;

                // The effect has to land in sv: a fire raises Power by the rule's amount, no fire leaves it.
                for (uint f = 2; f < 5; f++) Frame(bond, loop, f, edges, 0, ref reader);
                int after = loop.Read(unit, (int)Stat.Power);
                Assert.True(fired ? after == power + def.E0.Amount : after == power,
                    "Power " + power + " -> " + after + " but the reactor " + (fired ? "fired" : "did not fire"));
                return fired;
            }
            finally
            {
                bond.Dispose();
            }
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
