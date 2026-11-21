using System;
using System.Text;
using Bond;
using Needle;
using Needle.Tools;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public enum ArenaWho
    {
        Me = 1,
        MyTarget = 2,
        Aimed = 3,
        LastAttacker = 4,
        Selection = 5,
        Named = 6,
        Set = 7,
    }

    [NeedleTools]
    public partial interface IBondArenaCommands
    {
        [Tool("Deal physical damage to a target.")]
        void Hit([Param("Who to hit")] ArenaWho who = ArenaWho.MyTarget, [Param("Damage")] int damage = 20);

        [Tool("Deal physical damage to a named unit.")]
        void HitNamed([Param("Target unit name")] Utf8Text32 named, [Param("Damage")] int damage = 20);

        [Tool("Heal a unit.")]
        void Heal([Param("Who to heal")] ArenaWho who = ArenaWho.Me, [Param("Amount")] int amount = 25);

        [Tool("Boost power temporarily.")]
        void BoostPower([Param("Target")] ArenaWho who = ArenaWho.Me, [Param("Bonus")] int amount = 10, [Param("Duration")] int frames = 120);
    }

    public struct ArenaCommandHandler : IBondArenaCommands
    {
        public BondLoop Bond;
        public BondContext Context;
        public ushort Issuer;
        public ushort ConfidenceBp;
        public uint Now;
        public ushort HitVerb;
        public ushort HealVerb;
        public ushort BoostVerb;
        public AdmitResult LastResult;

        public void Hit(ArenaWho who = ArenaWho.MyTarget, int damage = 20)
        {
            BondCommand cmd = default;
            cmd.Verb = HitVerb;
            cmd.Who = (Who)who;
            cmd.Amount = damage;
            cmd.Presence = Has.Amount;
            LastResult = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);
        }

        public void HitNamed(Utf8Text32 named, int damage = 20)
        {
            BondCommand cmd = default;
            cmd.Verb = HitVerb;
            cmd.Who = Who.Named;
            cmd.NameHash = named.Length > 0 ? Hash64.Name(named.Span) : 0UL;
            cmd.Amount = damage;
            cmd.Presence = Has.Amount;
            LastResult = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);
        }

        public void Heal(ArenaWho who = ArenaWho.Me, int amount = 25)
        {
            BondCommand cmd = default;
            cmd.Verb = HealVerb;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence = Has.Amount;
            LastResult = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);
        }

        public void BoostPower(ArenaWho who = ArenaWho.Me, int amount = 10, int frames = 120)
        {
            BondCommand cmd = default;
            cmd.Verb = BoostVerb;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Frames = frames;
            cmd.Presence = Has.Amount | Has.Frames;
            LastResult = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);
        }
    }

    public unsafe class NeedleTypedDispatchTests
    {
        [Fact]
        public void NeedleGeneratedBindAndDispatchFeedsBondWithZeroWarmAlloc()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            var cfg = Bond.Gen.BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = TestArenaHelper.BuildLiveTables(plan, cfg);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;

            var bond = BondLoop.Create(bondCfg, live.Tables);
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1 });
                int hero = loop.Spawn(0);
                int boss = loop.Spawn(0);
                bond.Names.Add(Hash64.Name("Orc Boss"u8), (uint)boss);

                Assert.True(BondArenaCommands.Schema.Length > 0);
                Assert.True(BondArenaCommands.GrammarToolCount >= 4);

                var handler = new ArenaCommandHandler
                {
                    Bond = bond,
                    Context = new BondContext { SubmitFrame = 0, Speaker = (uint)hero, Target = (uint)boss, SetMask = BondIds.NoMask },
                    Issuer = 0,
                    ConfidenceBp = 10000,
                    Now = 0,
                    HitVerb = (ushort)live.VerbIndex("hit"),
                    HealVerb = (ushort)live.VerbIndex("heal"),
                    BoostVerb = (ushort)live.VerbIndex("boost_power"),
                };

                Assert.True(BondArenaCommands.TryBind(new FunctionCall("hit", "{\"who\":\"my_target\",\"damage\":35}"), out var cmdHit));
                BondArenaCommands.Dispatch(ref handler, cmdHit);
                Assert.Equal(Verdict.Accepted, handler.LastResult.Verdict);
                Assert.Equal((uint)boss, handler.LastResult.Target0);

                Assert.True(BondArenaCommands.TryBind(new FunctionCall("hit_named", "{\"named\":\"orc   boss\",\"damage\":15}"), out var cmdNamed));
                BondArenaCommands.Dispatch(ref handler, cmdNamed);
                Assert.Equal(Verdict.Accepted, handler.LastResult.Verdict);
                Assert.Equal((uint)boss, handler.LastResult.Target0);

                var sink = new Sv.Bond.SvBondSink<HostKernels, NoHostOpHandler>(loop, default);
                Assert.Equal(FrameResult.Ok, bond.Apply(0, ref sink));
                loop.Step();
                Assert.Equal(50, loop.Read(boss, (int)Intrinsic.Health));

                // Warm zero-allocation check using prebuilt FunctionCall + BondArenaCommands.Dispatch
                var warmCall = new FunctionCall("heal", "{\"who\":\"me\",\"amount\":10}");
                BondArenaCommands.TryBind(warmCall, out var warmCmd);
                BondArenaCommands.Dispatch(ref handler, warmCmd);

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    handler.Now = (uint)i;
                    handler.Context.SubmitFrame = (uint)i;
                    BondArenaCommands.Dispatch(ref handler, warmCmd);
                }
                long after = GC.GetAllocatedBytesForCurrentThread();
                Assert.Equal(0L, after - before);
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
