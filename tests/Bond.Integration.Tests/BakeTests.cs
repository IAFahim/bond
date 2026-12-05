using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Bond;
using Bond.Gen;
using Sv.Host;
using Sv.Rules;
using Sv.Rules.Emit;
using Xunit;
using Xunit.Abstractions;
using BakedKernels = Bond.Kernels.LegoBaked.HostKernels;
using LegoKernels = Sv.Kernels.Lego.HostKernels;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public unsafe class BakeTests
    {
        const int Health = 8;
        const int TickChannel = (int)Sv.Kernels.Lego.Channel.Tick;
        const int Frames = 160;

        static readonly int[] Cast = { 0, 0, 6, 15, 24, 10, 16, 19, 7, 0, 0, 19, 19, 0 };

        readonly ITestOutputHelper output;
        public BakeTests(ITestOutputHelper output) { this.output = output; }

        static string BakedFolder => Path.Combine(TestArenaHelper.BondRoot(), "tests", "Sv.Kernels.LegoBaked");
        static string PresetsPath => Path.Combine(TestArenaHelper.BondRoot(), "packs", "lego", BondRuleRows.FileName);
        static string CoveragePath => Path.Combine(BakedFolder, "coverage.bond.json");

        static BondBake.Result BakeInMemory(string rulesJson, out PackPlan plan)
        {
            (plan, _) = TestArenaHelper.LoadLegoPack();
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = LiveTables.Build(plan, cfg);
            var names = new PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            var tables = live.Tables;
            List<BondRuleRows.Loaded> rules = BondRuleRows.Load(rulesJson, ref names, ref tables);
            string svRules = File.ReadAllText(Path.Combine(TestArenaHelper.LegoPackFolder, BondBake.SvRulesFile));
            return BondBake.Bake(rules, svRules, plan.Schema, cfg, ref tables);
        }

        [Fact]
        public void EveryPresetBakesToAnSvRowOrSaysWhyNot()
        {
            BondBake.Result result = BakeInMemory(File.ReadAllText(PresetsPath), out _);
            output.WriteLine(BondBake.Report(result));
            var refused = new Dictionary<string, string>();
            foreach (BondBake.Baked b in result.Rules) if (!b.Ok) refused[b.Name] = b.Refused;

            Assert.Equal(7, result.Rules.Count);
            Assert.Equal(1, result.BakedCount);
            const string input = "it starts on an input; sv rows have no edge for an input, so it stays a reactor";
            const string grant = "boost_power is a StatGrant verb; an sv row can only send a record, so it needs a pack change (a card or a channel)";
            Assert.Equal(input, refused["reactive_thorns"]);
            Assert.Equal(grant, refused["low_hp_shield"]);
            Assert.Equal(grant, refused["loop_trap_first"]);
            Assert.Equal(grant, refused["loop_trap_second"]);
            Assert.Equal(input, refused["readme_example"]);
            Assert.Equal(input, refused["low_hp_not_stunned"]);

            BondBake.Baked wind = result.Rules[6];
            Assert.Equal("second_wind", wind.Name);
            Assert.True(wind.Ok, wind.Refused);
            Assert.Equal("{\"id\":9007,\"name\":\"bond_second_wind\",\"layer\":\"edge\",\"event\":\"LowHealth\",\"edge\":\"enter\","
                + "\"when\":{\"gt\":[{\"mul\":[\"self.Health\",20]},{\"mul\":[1,\"self.MaxHealth\"]}]},"
                + "\"then\":[{\"emit\":{\"to\":\"Self\",\"channel\":\"Healing\",\"amount\":20}}]}", wind.Row);
            Assert.Contains(wind.Warnings, w => w.Contains("owner_only_heal (record.source)") && w.Contains("immune_by_kind_mask (record.kind)"));
        }

        [Fact]
        public void RulesSvRowsCannotSayAreRefusedWithAReason()
        {
            const string json = """
            { "rules": [
              { "name": "on_a_clip", "when": { "clip": "IntroClip", "edge": "starts" }, "then": [ { "verb": "heal", "amount": 5 } ] },
              { "name": "on_an_area", "when": { "area": "FireZone", "edge": "entered" }, "then": [ { "verb": "heal", "amount": 5 } ] },
              { "name": "for_one_unit", "when": { "event": "Dead" }, "for": { "unit": 3 }, "then": [ { "verb": "heal", "amount": 5 } ] },
              { "name": "for_a_template", "when": { "event": "Dead" }, "for": { "template": "sniper" }, "then": [ { "verb": "heal", "amount": 5 } ] },
              { "name": "to_the_other", "when": { "event": "Dead" }, "then": [ { "verb": "heal", "amount": 5, "to": "other" } ] },
              { "name": "only_once", "when": { "event": "Dead" }, "then": [ { "verb": "heal", "amount": 5 } ], "hold": "once" },
              { "name": "a_stun", "when": { "event": "Dead" }, "then": [ { "verb": "stun", "amount": 5, "frames": 10 } ] },
              { "name": "while_low", "when": { "event": "LowHealth" }, "then": [ { "verb": "boost_power", "amount": 10 } ], "hold": "while" },
              { "name": "no_such_event", "when": { "event": "Asleep" }, "then": [ { "verb": "heal", "amount": 5 } ] }
            ] }
            """;
            BondBake.Result result = BakeInMemory(json, out _);
            output.WriteLine(BondBake.Report(result));
            Assert.Equal(0, result.BakedCount);
            string[] expected =
            {
                "it starts on a tl clip; sv rows have no edge for a clip, so it stays a reactor",
                "it starts on a Gi area; sv rows have no edge for an area, so it stays a reactor",
                "it is for one unit; a unit is a slot at run time, and an sv row is written for the pack",
                "it is for one template; sv conditions cannot read a unit's template",
                "heal goes to the other unit; an sv event has no other unit",
                "\"once\" needs a memory of the first fire; an sv row has none",
                "stun is a FlagGrant verb; an sv row can only send a record, so it needs a pack change (a card or a channel)",
                "a \"while\" rule takes its grants back when the trigger ends; an sv row has no grants",
            };
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], result.Rules[i].Refused);
            Assert.StartsWith("the rule does not build: ", result.Rules[8].Refused);
            Assert.Equal(File.ReadAllText(Path.Combine(TestArenaHelper.LegoPackFolder, BondBake.SvRulesFile)), result.RulesJson);
        }

        [Fact]
        public void TheBakedTestPackIsTheBakeOfTodaysPacksAndSvCompilesIt()
        {
            string fresh = Path.Combine(Path.GetTempPath(), "bond-bake-" + Guid.NewGuid().ToString("N"));
            try
            {
                BondBake.Result result = BondBake.BakeFolder(TestArenaHelper.LegoPackFolder,
                    Path.Combine(TestArenaHelper.BondRoot(), "packs", "lego", "speak.bond.json"),
                    Path.Combine(TestArenaHelper.BondRoot(), "packs", "lego", "words.bond.json"),
                    new[] { PresetsPath, CoveragePath }, fresh);
                output.WriteLine(BondBake.Report(result));
                Assert.Equal(5, result.BakedCount);
                Assert.Contains(result.Rules[7].Warnings, w => w.Contains("it reads LowHealth, which sv updates after the trigger") && w.Contains("IAFahim/sv#143"));
                Assert.DoesNotContain(result.Rules[9].Warnings, w => w.Contains("sv#143"));
                foreach (string file in Directory.GetFiles(fresh, "*.sv.json"))
                {
                    string committed = Path.Combine(BakedFolder, "pack", Path.GetFileName(file));
                    Assert.True(File.Exists(committed), committed + " is missing; run bash eng/bake-lego.sh");
                    Assert.True(File.ReadAllText(file) == File.ReadAllText(committed),
                        Path.GetFileName(file) + " differs from a fresh bake of today's packs; run bash eng/bake-lego.sh");
                }
                Assert.Equal(Directory.GetFiles(fresh, "*.sv.json").Length, Directory.GetFiles(Path.Combine(BakedFolder, "pack"), "*.sv.json").Length);
            }
            finally
            {
                if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            }

            var compiled = PackEmitter.Compile(PackEmitter.ReadFolder(Path.Combine(BakedFolder, "pack")));
            Assert.Equal(0, compiled.Diagnostics.Errors);
            Assert.Equal(default(BakedKernels).PackHash, HostPack.From(compiled.Plan).PackHash);
        }

        [Fact]
        public void ARecordedSessionGivesTheSameSvDigestOnEveryFrameWithTheReactorsAndWithTheBakedRows()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            var compiled = PackEmitter.Compile(PackEmitter.ReadFolder(Path.Combine(BakedFolder, "pack")));
            Assert.Equal(0, compiled.Diagnostics.Errors);
            HostPack bakedPack = HostPack.From(compiled.Plan);
            var cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = LiveTables.Build(plan, cfg);
            var names = new PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
            var tables = live.Tables;
            var rules = new List<BondRuleRows.Loaded>(BondRuleRows.LoadFile(PresetsPath, ref names, ref tables));
            rules.AddRange(BondRuleRows.LoadFile(CoveragePath, ref names, ref tables));
            var baked = new List<ReactorDef>();
            var bakedNames = new List<string>();
            foreach (BondRuleRows.Loaded rule in rules)
            {
                if (rule.Ok && rule.Rule.Count == 1 && rule.Rule.On.Edge != EdgeKind.Input && rule.Name != "low_hp_shield" && !rule.Name.StartsWith("loop_trap", StringComparison.Ordinal))
                {
                    baked.Add(rule.Rule.On);
                    bakedNames.Add(rule.Name);
                }
            }
            Assert.Equal(new[] { "second_wind", "cover_stunned_while_low", "cover_stun_ends", "cover_phoenix_ash", "cover_low_and_unshielded" }, bakedNames);

            Run withReactors = Play<LegoKernels>(pack, live, baked.ToArray());
            Run withRows = Play<BakedKernels>(bakedPack, live, Array.Empty<ReactorDef>());
            Run withNeither = Play<LegoKernels>(pack, live, Array.Empty<ReactorDef>());

            int firstDifference = -1;
            for (int f = 0; f < Frames; f++)
                if (withReactors.Digests[f] != withRows.Digests[f] && firstDifference < 0) firstDifference = f;
            if (firstDifference >= 0)
            {
                for (int f = Math.Max(0, firstDifference - 2); f <= Math.Min(Frames - 1, firstDifference + 2); f++)
                    output.WriteLine("frame " + f + "  reactors " + withReactors.Health[f] + "\n          rows     " + withRows.Health[f]);
            }
            Assert.True(firstDifference < 0, "the sv digests differ first at frame " + firstDifference);

            output.WriteLine(Frames + " frames, the same sv digest on every one; " + withReactors.Fires + " reactor fires");
            for (int f = 0; f < Frames; f++) if (withReactors.Health[f] != withNeither.Health[f]) { output.WriteLine("first frame the rules change: " + f); break; }
            Assert.Equal(0, withReactors.Suppressed);
            Assert.Equal(0, withReactors.Dropped);
            Assert.Equal(0, withReactors.Rejected);
            Assert.True(withReactors.Fires >= baked.Count, withReactors.Fires + " fires");

            for (int r = 0; r < baked.Count; r++)
            {
                Run alone = Play<LegoKernels>(pack, live, new[] { baked[r] });
                int changed = -1;
                for (int f = 0; f < Frames && changed < 0; f++) if (alone.Digests[f] != withNeither.Digests[f]) changed = f;
                output.WriteLine(bakedNames[r] + ": " + alone.Fires + " fires, first changes sv at frame " + changed);
                Assert.True(changed >= 0, bakedNames[r] + " never changes sv in the recorded session, so the session does not test it");
            }
        }

        sealed class Run
        {
            public readonly ulong[] Digests = new ulong[Frames];
            public readonly string[] Health = new string[Frames];
            public long Fires, Suppressed, Dropped, Rejected;
        }

        static Run Play<TKernels>(HostPack pack, LiveBondTables live, ReactorDef[] armed) where TKernels : struct, IPackKernels
        {
            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            var bond = BondLoop.Create(bondCfg, live.Tables);
            try
            {
                using var loop = new FrameLoop<TKernels>(pack, new SvHostOptions { EntityCapacity = 1024, Workers = 1 });
                using var session = new Sv.Bond.BondSession<TKernels, NoHostOpHandler>(bond, loop, default);
                var slots = new int[Cast.Length];
                for (int i = 0; i < Cast.Length; i++) slots[i] = loop.Spawn(Cast[i]);

                var ctx0 = BondContext.Empty(0);
                ushort arm = (ushort)live.VerbIndex("arm_reactor");
                foreach (ReactorDef rule in armed)
                {
                    ReactorDef def = rule;
                    int id = bond.DefineReactor(ref def);
                    Assert.True(id >= 0, "DefineReactor refused a baked rule");
                    var cmd = new BondCommand { Verb = arm, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)id };
                    Assert.Equal(Verdict.Accepted, bond.Admit(ref cmd, ref ctx0, 0, 10000, 0).Verdict);
                }

                var run = new Run();
                long fires = bond.Stats.Fires, suppressed = bond.Stats.Suppressed, dropped = bond.Stats.DerivedDropped, rejected = bond.Stats.DerivedRejected;
                for (uint f = 0; f < Frames; f++)
                {
                    foreach (Said said in Script(f))
                    {
                        var ctx = BondContext.Empty(f);
                        ctx.Speaker = (uint)slots[0];
                        ctx.Target = (uint)slots[said.Unit];
                        var cmd = new BondCommand { Verb = (ushort)live.VerbIndex(said.Verb), Who = Who.MyTarget, Presence = Has.Amount, Amount = said.Amount };
                        if (said.Frames > 0) { cmd.Frames = said.Frames; cmd.Presence |= Has.Frames; }
                        Assert.Equal(Verdict.Accepted, bond.Admit(ref cmd, ref ctx, 0, 10000, f).Verdict);
                    }
                    foreach (int s in slots) Assert.True(loop.Send(s, Sv.EffectKey.NoSource, 0, TickChannel, 1));
                    session.Tick();
                    run.Digests[f] = loop.Digest();
                    var hp = new StringBuilder();
                    foreach (int s in slots) hp.Append(loop.Read(s, Health)).Append(' ');
                    run.Health[f] = hp.ToString();
                }
                run.Fires = bond.Stats.Fires - fires;
                run.Suppressed = bond.Stats.Suppressed - suppressed;
                run.Dropped = bond.Stats.DerivedDropped - dropped;
                run.Rejected = bond.Stats.DerivedRejected - rejected;
                return run;
            }
            finally
            {
                bond.Dispose();
            }
        }

        readonly struct Said
        {
            public readonly int Unit;
            public readonly string Verb;
            public readonly int Amount;
            public readonly int Frames;

            public Said(int unit, string verb, int amount, int frames = 0)
            {
                Unit = unit;
                Verb = verb;
                Amount = amount;
                Frames = frames;
            }
        }

        static IEnumerable<Said> Script(uint frame)
        {
            switch (frame)
            {
                case 3:
                    yield return new Said(0, "hit", 75);
                    yield return new Said(1, "hit", 95);
                    yield return new Said(2, "hit", 120);
                    break;
                case 9:
                    yield return new Said(0, "hit", 10);
                    yield return new Said(9, "hit", 72);
                    break;
                case 12:
                    yield return new Said(9, "stun", 5, 20);
                    yield return new Said(10, "stun", 5, 6);
                    break;
                case 14:
                    yield return new Said(0, "hit", 12);
                    yield return new Said(3, "hit", 30);
                    yield return new Said(4, "hit", 10);
                    yield return new Said(5, "hit", 80);
                    break;
                case 20:
                    yield return new Said(0, "hit", 20);
                    yield return new Said(6, "hit", 40);
                    yield return new Said(7, "hit", 450);
                    yield return new Said(8, "hit", 60);
                    break;
                case 27:
                    yield return new Said(0, "hit", 30);
                    yield return new Said(4, "hit", 30);
                    yield return new Said(8, "hit", 30);
                    break;
                case 40:
                    yield return new Said(7, "hit", 30);
                    yield return new Said(1, "hit", 10);
                    yield return new Said(10, "hit", 60);
                    break;
                case 50:
                    yield return new Said(11, "hit", 474);
                    yield return new Said(12, "hit", 475);
                    break;
                case 60:
                    yield return new Said(6, "hit", 70);
                    yield return new Said(9, "heal", 40);
                    break;
                case 70:
                    yield return new Said(13, "hit", 80);
                    yield return new Said(13, "stun", 5, 10);
                    break;
                case 90:
                    yield return new Said(0, "heal", 60);
                    yield return new Said(0, "hit", 50);
                    break;
            }
        }
    }
}
