using System;
using Bond;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(GiWorldsCollection.Name)]
    public unsafe class MotionAndAuraUndoTests
    {
        sealed class Playground : IDisposable
        {
            public readonly LiveBondTables Live;
            public readonly BondLoop Bond;
            public readonly FrameLoop<HostKernels> Loop;
            public readonly GiBridgeState Gi;
            public readonly SaBridgeState Sa;
            public readonly BondSession<HostKernels, CompositeHostHandler<NoHostOpHandler, GiBondBridge, SaMotionBridge>> Session;
            public readonly int Unit;
            public BondContext Context;

            public Playground()
            {
                var (plan, pack) = TestArenaHelper.LoadLegoPack();
                Live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
                BondConfig config = BondConfig.Default;
                config.Window = 256;
                config.KeepBack = 64;
                config.InputDelay = 0;
                Bond = BondLoop.Create(config, Live.Tables);
                Loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 128, Workers = 1 });
                Gi = GiBridgeState.WithOwnWorld(trackedEntities: 64, defaultGain: 25);
                Sa = new SaBridgeState(new[] { 1.0f, 0.5f, 2.0f }, trackedEntities: 64);
                var host = new CompositeHostHandler<NoHostOpHandler, GiBondBridge, SaMotionBridge>(default, new GiBondBridge(Gi), new SaMotionBridge(Sa));
                Session = new BondSession<HostKernels, CompositeHostHandler<NoHostOpHandler, GiBondBridge, SaMotionBridge>>(Bond, Loop, host, gi: Gi, sa: Sa, packHash: Live.Output.PackHash);
                Unit = Loop.Spawn(0);
                Gi.SetEntityPosition(Unit, 16f, 16f);
                Context = BondContext.Empty(0);
                Context.Speaker = (uint)Unit;
                Context.Target = (uint)Unit;
                Context.PlaceX = 16;
                Context.PlaceY = 16;
            }

            public Verdict Say(string verb, int amount = int.MinValue, int frames = 0)
            {
                var cmd = new BondCommand { Verb = (ushort)Live.VerbIndex(verb), Who = Who.MyTarget };
                if (verb == "undo") cmd.Who = Who.None;
                if (amount != int.MinValue) { cmd.Amount = amount; cmd.Presence |= Has.Amount; }
                if (frames != 0) { cmd.Frames = frames; cmd.Presence |= Has.Frames; }
                Context.SubmitFrame = Bond.NextFrame;
                return Bond.Admit(ref cmd, ref Context, 0, 10000, Bond.NextFrame).Verdict;
            }

            public void Run(int frames)
            {
                for (int i = 0; i < frames; i++) Session.Tick();
            }

            public bool Plays(ushort clip) => Sa.IsPlaying(Unit, clip);

            public short AuraUnderTheUnit => Gi.QueryAt(16f, 16f);

            public void Dispose()
            {
                Session.Dispose();
                Gi.Dispose();
                Loop.Dispose();
                Live.Dispose();
            }
        }

        [Fact]
        public void UndoStopsTheMotionItStarted()
        {
            using var p = new Playground();
            Assert.Equal(Verdict.Accepted, p.Say("play_motion", 1));
            p.Run(3);
            Assert.True(p.Plays(1));

            Assert.Equal(Verdict.Accepted, p.Say("undo"));
            p.Run(3);
            Assert.False(p.Plays(1));
        }

        [Fact]
        public void AMotionForSomeFramesStopsByItself()
        {
            using var p = new Playground();
            Assert.Equal(Verdict.Accepted, p.Say("play_motion", 2, frames: 10));
            p.Run(5);
            Assert.True(p.Plays(2));
            p.Run(10);
            Assert.False(p.Plays(2));
        }

        [Fact]
        public void StopMotionStopsOnlyThatClip()
        {
            using var p = new Playground();
            Assert.Equal(Verdict.Accepted, p.Say("play_motion", 0));
            p.Run(2);
            Assert.Equal(Verdict.Accepted, p.Say("stop_motion", 1));
            p.Run(2);
            Assert.True(p.Plays(0));
            Assert.Equal(Verdict.Accepted, p.Say("stop_motion", 0));
            p.Run(2);
            Assert.False(p.Plays(0));
        }

        [Fact]
        public void AnAuraCanBeWeakenedAndRemoved()
        {
            using var p = new Playground();
            Assert.Equal(Verdict.Accepted, p.Say("place_aura"));
            p.Run(2);
            short placed = p.AuraUnderTheUnit;
            Assert.True(placed > 0);

            Assert.Equal(Verdict.Accepted, p.Say("set_aura_gain", 5));
            p.Run(2);
            short weaker = p.AuraUnderTheUnit;
            Assert.InRange(weaker, (short)1, (short)(placed - 1));

            Assert.Equal(Verdict.Accepted, p.Say("remove_aura"));
            p.Run(2);
            Assert.Equal(0, p.AuraUnderTheUnit);
        }

        [Fact]
        public void RewindBringsBackAMotionThatUndoStopped()
        {
            using var p = new Playground();
            Assert.Equal(Verdict.Accepted, p.Say("play_motion", 1));
            p.Run(4);
            float before = p.Sa.NormalizedTime(p.Unit, 1);
            Assert.Equal(Verdict.Accepted, p.Say("undo"));
            p.Run(4);
            Assert.False(p.Plays(1));

            Assert.True(p.Session.TryGoBack(4, out uint at));
            Assert.Equal(4u, at);
            Assert.True(p.Plays(1));
            Assert.Equal(before, p.Sa.NormalizedTime(p.Unit, 1));
        }
    }
}
