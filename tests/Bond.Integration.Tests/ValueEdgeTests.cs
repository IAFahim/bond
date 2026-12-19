using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public unsafe class ValueEdgeTests
    {
        sealed class Arena : IDisposable
        {
            public readonly LiveBondTables Live;
            public readonly BondLoop Bond;
            public readonly FrameLoop<HostKernels> Loop;
            public readonly BondDriver<HostKernels, NoHostOpHandler> Driver;
            public readonly int Hero, Other;
            public PackRuleNames Names;
            BondContext context;

            public Arena()
            {
                var (plan, pack) = TestArenaHelper.LoadLegoPack();
                var config = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
                Live = LiveTables.Build(plan, config);
                Names = new PackRuleNames(plan.Schema, config, Live.Output.VerbIndexByName);
                BondConfig bondConfig = BondConfig.Default;
                bondConfig.InputDelay = 0;
                Bond = BondLoop.Create(bondConfig, Live.Tables);
                Loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 128, Workers = 1, FramesPerEpoch = 1 });
                Hero = Loop.Spawn(0);
                Other = Loop.Spawn(0);
                Driver = new BondDriver<HostKernels, NoHostOpHandler>(Bond, Loop);
                context = BondContext.Empty(0);
            }

            public ReactorDef Rule(string text)
            {
                TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes(text), ref Names, out ReactorDef d);
                Assert.True(parsed.Ok, text + ": " + parsed.Error + " at " + parsed.Position);
                return d;
            }

            public void Arm(string text)
            {
                ReactorDef d = Rule(text);
                int id = Bond.DefineReactor(ref d);
                Assert.True(id >= 0);
                var arm = new BondCommand { Verb = (ushort)Live.VerbIndex("arm_reactor"), Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)id };
                Assert.Equal(Verdict.Accepted, Bond.Admit(ref arm, ref context, 0, 10000, Bond.NextFrame).Verdict);
                Driver.Tick();
            }

            public void Say(string verb, int target, int amount)
            {
                context.Speaker = (uint)target;
                context.Target = (uint)target;
                var cmd = new BondCommand { Verb = (ushort)Live.VerbIndex(verb), Who = Who.MyTarget, Amount = amount, Presence = Has.Amount };
                Assert.Equal(Verdict.Accepted, Bond.Admit(ref cmd, ref context, 0, 10000, Bond.NextFrame).Verdict);
            }

            public int Power(int unit) => Loop.Read(unit, (int)Stat.Power);
            public int Health(int unit) => Loop.Read(unit, (int)Intrinsic.Health);
            public string State => Power(Hero) + "/" + Health(Hero) + " " + Power(Other) + "/" + Health(Other) + " d" + Loop.World.Digest().ToString("X");

            public void Run(int frames)
            {
                for (int i = 0; i < frames; i++) Driver.Tick();
            }

            public void Dispose()
            {
                Driver.Dispose();
                Bond.Dispose();
                Loop.Dispose();
                Live.Dispose();
            }
        }

        [Fact]
        public void AUnitWhoseHealthDropsFiresTheRuleOnItselfOnly()
        {
            using var a = new Arena();
            a.Say("hit", a.Hero, 10);
            a.Run(3);
            int hp = a.Health(a.Hero);
            Assert.True(hp < 100, "the hit landed before the rule was armed: " + hp);

            a.Arm("WHEN value Health drops THEN boost_power 5");
            int heroPower = a.Power(a.Hero), otherPower = a.Power(a.Other);
            a.Run(3);
            Assert.Equal(heroPower, a.Power(a.Hero));

            a.Say("hit", a.Hero, 10);
            a.Run(3);
            Assert.Equal(heroPower + 5, a.Power(a.Hero));
            Assert.Equal(otherPower, a.Power(a.Other));

            a.Say("heal", a.Hero, 5);
            a.Run(3);
            Assert.Equal(heroPower + 5, a.Power(a.Hero));
            Assert.Equal(1, a.Driver.ValueEdges.Watched);
        }

        [Fact]
        public void ARisingValueIsItsOwnTrigger()
        {
            using var a = new Arena();
            a.Say("hit", a.Other, 30);
            a.Run(3);
            a.Arm("WHEN value Health rises THEN boost_power 3");
            int before = a.Power(a.Other);
            a.Say("hit", a.Other, 5);
            a.Run(3);
            Assert.Equal(before, a.Power(a.Other));
            a.Say("heal", a.Other, 10);
            a.Run(3);
            Assert.Equal(before + 3, a.Power(a.Other));
        }

        [Fact]
        public void RewindAndReplayRaiseTheSameValueEdges()
        {
            using var a = new Arena();
            a.Arm("WHEN value Health drops THEN boost_power 2");
            var straight = new List<string>();
            uint start = a.Bond.NextFrame;
            for (int i = 0; i < 24; i++)
            {
                if (i % 5 == 1) a.Say("hit", i % 2 == 0 ? a.Hero : a.Other, 4);
                if (i % 7 == 3) a.Say("heal", a.Hero, 3);
                a.Driver.Tick();
                straight.Add(a.State);
            }
            uint end = a.Bond.NextFrame;
            foreach (uint back in new uint[] { start + 20, start + 9, start + 2, start })
            {
                Assert.True(a.Driver.TryGoBack(back, out uint at), a.Driver.RefusedBy);
                while (a.Bond.NextFrame < end)
                {
                    int i = (int)(a.Bond.NextFrame - start);
                    a.Driver.Tick();
                    Assert.Equal(straight[i], a.State);
                }
            }
        }

        [Fact]
        public void TheLoopCheckSeesAHitThatAnswersAHit()
        {
            using var a = new Arena();
            ReactorDef hitBack = a.Rule("WHEN value Health drops THEN hit 1");
            ReactorDef boost = a.Rule("WHEN value Health drops THEN boost_power 1");
            ReactorDef onPower = a.Rule("WHEN value Power rises THEN boost_power 1");
            Assert.True(RuleForm.Feeds(ref hitBack, ref hitBack, ref a.Live.Tables, 4), "a hit lowers Health, so it feeds its own trigger");
            Assert.False(RuleForm.Feeds(ref boost, ref boost, ref a.Live.Tables, 4), "boosting Power does not lower Health");
            Assert.True(RuleForm.Feeds(ref boost, ref onPower, ref a.Live.Tables, 4), "boosting Power raises it");
        }

        [Fact]
        public void TheRuleRowWritesAndReadsBack()
        {
            using var a = new Arena();
            ReactorDef d = a.Rule("WHEN value Health drops THEN boost_power 5");
            string row = BondRuleRows.Write("hurt", ref d, ref a.Names);
            Assert.Contains("\"when\":{\"value\":\"Health\",\"edge\":\"drops\"}", row);
            var back = Assert.Single(BondRuleRows.Load("{ \"rules\": [" + row + "] }", ref a.Names, ref a.Live.Tables));
            Assert.True(back.Ok, back.Error);
            Assert.Equal(RuleForm.Hash(ref d), back.Rule.Hash);
        }
    }
}
