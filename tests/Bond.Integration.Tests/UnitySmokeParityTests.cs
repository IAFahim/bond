using System;
using System.Globalization;
using System.Text;
using Bond;
using Bond.Lego;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public unsafe class UnitySmokeParityTests
    {
        const string UnityEditorLine = "BOND_SV_SMOKE frame=300 digest=0x2794B8B92372276B bond=0xBAD7036EDAA1BA42 replay=same rules=hash-ok fires=1";

        static readonly (string Name, int Template)[] DefaultCast =
        {
            ("dummy", 0), ("rifleman", 2), ("beast", 3), ("shielded", 6),
            ("vampire", 7), ("thorny", 8), ("phoenix", 16), ("tank", 19),
        };

        const ushort Designer = 0, Player = 2;
        const int Dummy = 0, Rifleman = 1, Beast = 2, Vampire = 4, Tank = 7;
        const int HistoryFrames = 64, ScriptFrames = 60, RewindFrames = 30, SlotsPerSvChunk = 64;

        [Fact]
        public void TheSvPlaygroundSmokeScriptPrintsTheUnityEditorsLineInPlainDotNet()
        {
            Assert.Equal(UnityEditorLine, PlayTheSmokeScript(300));
        }

        [Fact]
        public void TheUnityPackagesGeneratedTablesAreForTheSvLegoPackOfThisCheckout()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            global::Bond.Gen.BondPackConfig cfg = global::Bond.Gen.BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);
            Assert.Equal(BondGeneratedTables.GeneratedPackHash, live.Output.PackHash);
        }

        static string PlayTheSmokeScript(int frames)
        {
            var (_, pack) = TestArenaHelper.LoadLegoPack();
            using var tables = new BondGeneratedTables();
            var names = default(GeneratedRuleNames);
            int capacity = SlotsPerSvChunk * DefaultCast.Length;
            BondConfig cfg = BondConfig.Default;
            cfg.KeepBack = HistoryFrames;
            cfg.InputDelay = 0;
            cfg.Window = WindowFor(HistoryFrames, cfg.InputDelay, cfg.MaxDefer);
            cfg.ChunkCount = capacity / SlotsPerSvChunk;
            var bond = BondLoop.Create(cfg, tables.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = capacity, FramesPerEpoch = 1, RingEpochs = 2 * HistoryFrames });
                using var session = new BondSession<HostKernels, NoHostOpHandler>(bond, loop, default, packHash: BondGeneratedTables.GeneratedPackHash);
                var slots = new int[DefaultCast.Length];
                for (int i = 0; i < DefaultCast.Length; i++)
                {
                    slots[i] = loop.Spawn(DefaultCast[i].Template);
                    bond.Names.Add(Hash64.Name(Encoding.UTF8.GetBytes(DefaultCast[i].Name)), (uint)slots[i]);
                }

                bool firstRuleHashMatches = ArmPackRule(bond, ref names, 0);
                bool secondRuleHashMatches = ArmPackRule(bond, ref names, 1);
                StepTo(session, 10);
                Say(bond, ref tables.Tables, ref names, slots, "hit", Beast, 60, 0, Designer, 10000, Dummy);
                Say(bond, ref tables.Tables, ref names, slots, "stun", Vampire, 0, 120, Designer, 10000, Dummy);
                Say(bond, ref tables.Tables, ref names, slots, "hit", Tank, 40, 0, Player, 5000, Dummy);
                bond.Confirm(Player, bond.NextFrame);
                Assert.True(names.Find(NameKind.Input, Encoding.UTF8.GetBytes("HitButton"), out uint hitButton));
                session.InjectInputEdge((ushort)hitButton, (uint)slots[Rifleman]);
                StepTo(session, ScriptFrames);

                ulong digestBeforeRewind = loop.Digest();
                ulong bondBeforeRewind = bond.StateHash();
                Assert.True(session.Rewind((uint)(ScriptFrames - RewindFrames)));
                StepTo(session, ScriptFrames);
                bool sameAfterReplay = loop.Digest() == digestBeforeRewind && bond.StateHash() == bondBeforeRewind;
                StepTo(session, frames);

                return string.Format(CultureInfo.InvariantCulture,
                    "BOND_SV_SMOKE frame={0} digest=0x{1:X16} bond=0x{2:X16} replay={3} rules={4} fires={5}",
                    bond.NextFrame, loop.Digest(), bond.StateHash(), sameAfterReplay ? "same" : "DIFFERENT",
                    firstRuleHashMatches && secondRuleHashMatches ? "hash-ok" : "hash-differs", bond.Stats.Fires);
            }
            finally
            {
                bond.Dispose();
            }
        }

        static bool ArmPackRule(BondLoop bond, ref GeneratedRuleNames names, int row)
        {
            Assert.Null(BondGeneratedRules.OffTexts[row]);
            Assert.True(RuleText.Parse(Encoding.UTF8.GetBytes(BondGeneratedRules.Texts[row]), ref names, out ReactorDef rule).Ok);
            bool hashMatches = RuleForm.Hash(ref rule) == BondGeneratedRules.Hashes[row];
            int reactor = bond.FindReactor(ref rule);
            if (reactor < 0) reactor = bond.DefineReactor(ref rule);
            Assert.True(names.Find(NameKind.Verb, Encoding.UTF8.GetBytes("arm_reactor"), out uint armVerb));
            var arm = new BondCommand { Verb = (ushort)armVerb, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)reactor };
            var ctx = BondContext.Empty(bond.NextFrame);
            Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref ctx, Designer, 10000, bond.NextFrame).Verdict);
            return hashMatches;
        }

        static void Say(BondLoop bond, ref BondTables tables, ref GeneratedRuleNames names, int[] slots, string verbName,
            int target, int amount, int frames, ushort issuer, int confidenceBp, int speaker)
        {
            Assert.True(names.Find(NameKind.Verb, Encoding.UTF8.GetBytes(verbName), out uint verb));
            VerbRow* row = tables.Verbs + verb;
            var cmd = new BondCommand { Verb = (ushort)verb };
            if ((row->WhoMask & (1 << (int)Who.MyTarget)) != 0) cmd.Who = Who.MyTarget;
            else if ((row->WhoMask & (1 << (int)Who.Me)) != 0) cmd.Who = Who.Me;
            else cmd.Who = Who.None;
            if (amount != 0) { cmd.Amount = amount; cmd.Presence |= Has.Amount; }
            if (frames != 0) { cmd.Frames = frames; cmd.Presence |= Has.Frames; }
            Assert.NotEqual(Recipe.RevokeAll, row->Recipe);
            Assert.Equal(VerbFlags.None, row->Flags & VerbFlags.WithPlace);
            var ctx = BondContext.Empty(bond.NextFrame);
            ctx.Speaker = (uint)slots[speaker];
            ctx.Target = (uint)slots[target];
            ctx.Aimed = ctx.Target;
            bond.Admit(ref cmd, ref ctx, issuer, confidenceBp, bond.NextFrame);
        }

        static void StepTo(BondSession<HostKernels, NoHostOpHandler> session, int frame)
        {
            while (session.Bond.NextFrame < (uint)frame)
                session.Tick();
        }

        static int WindowFor(int keepBack, int inputDelay, int maxDefer)
        {
            int need = Math.Max(256, keepBack + inputDelay + maxDefer + 2);
            int window = 8;
            while (window < need) window <<= 1;
            return window;
        }
    }
}
