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
        // One tool for a verb that takes names: a free-text target whose doc lists the keywords. Measured on
        // Needle 3 (issue #7): a split hit(who)/hit_named(named) pair sent "hit my target" to hit_named and
        // "attack the goblin" to heal; this shape gets every hit/attack sentence of the probe right. Verbs that
        // take no names keep the enum: a free-text target on every tool collapsed the model's confidence.
        [Tool("Hit or attack a target for damage.")]
        void Hit([Arg(Inferred = true), Param("me, my_target, aimed, last_attacker, selection, or a unit's name")] Utf8Text32 target, [Param("Damage")] int damage = 20);

        [Tool("Heal a unit.")]
        void Heal([Arg(Inferred = true), Param("Who to heal")] ArenaWho who = ArenaWho.Me, [Param("Amount")] int amount = 25);

        [Tool("Boost power temporarily.")]
        void BoostPower([Arg(Inferred = true), Param("Target")] ArenaWho who = ArenaWho.Me, [Param("Bonus")] int amount = 10, [Param("Duration")] int frames = 120);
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

        public void Hit(Utf8Text32 target, int damage = 20)
        {
            BondCommand cmd = default;
            cmd.Verb = HitVerb;
            cmd.Who = WhoOf(target.Span);
            if (cmd.Who == Who.Named) cmd.NameHash = target.Length > 0 ? Hash64.Name(target.Span) : 0UL;
            cmd.Amount = damage;
            cmd.Presence = Has.Amount;
            LastResult = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);
        }

        /// <summary>A keyword from the hit tool's target doc maps to its Who; anything else is a unit name.
        /// ASCII case and '_' versus ' ' are ignored, so "my target" and "My_Target" are the keyword too.</summary>
        public static Who WhoOf(ReadOnlySpan<byte> s)
        {
            if (Keyword(s, "me"u8)) return Who.Me;
            if (Keyword(s, "my_target"u8)) return Who.MyTarget;
            if (Keyword(s, "aimed"u8)) return Who.Aimed;
            if (Keyword(s, "last_attacker"u8)) return Who.LastAttacker;
            if (Keyword(s, "selection"u8)) return Who.Selection;
            return Who.Named;
        }

        static bool Keyword(ReadOnlySpan<byte> s, ReadOnlySpan<byte> word)
        {
            if (s.Length != word.Length) return false;
            for (int i = 0; i < s.Length; i++)
            {
                byte c = s[i];
                if (c == (byte)' ') c = (byte)'_';
                else if (c >= (byte)'A' && c <= (byte)'Z') c = (byte)(c + 32);
                if (c != word[i]) return false;
            }
            return true;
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
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);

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
                Assert.Equal(3, BondArenaCommands.GrammarToolCount); // hit, heal, boost_power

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

                Assert.True(BondArenaCommands.TryBind(new FunctionCall("hit", "{\"target\":\"my_target\",\"damage\":35}"), out var cmdHit));
                BondArenaCommands.Dispatch(ref handler, cmdHit);
                Assert.Equal(Verdict.Accepted, handler.LastResult.Verdict);
                Assert.Equal((uint)boss, handler.LastResult.Target0);

                Assert.True(BondArenaCommands.TryBind(new FunctionCall("hit", "{\"target\":\"orc   boss\",\"damage\":15}"), out var cmdNamed));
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
