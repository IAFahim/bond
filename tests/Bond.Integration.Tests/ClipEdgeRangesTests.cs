using System;
using Bond;
using Bond.Gen;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Tl;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    public unsafe class ClipEdgeRangesTests
    {
        sealed class Playground : IDisposable
        {
            public readonly LiveBondTables Live;
            public readonly BondLoop Bond;
            public readonly FrameLoop<HostKernels> Loop;
            public readonly TimelineWorld Timelines;
            public readonly PlaybackTable Players;
            public readonly TlBridgeState Tl;
            public readonly SaBridgeState Sa;
            public readonly BondSession<HostKernels, CompositeHostHandler<TlBondBridge, NoHostOpHandler, SaMotionBridge>> Session;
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
                Timelines = new TimelineWorld(TestArenaHelper.BuildMinimalLibrary(4, 120));
                Players = new PlaybackTable(64, 4);
                Tl = new TlBridgeState(Timelines, Players, trackedEntities: 64);
                Sa = new SaBridgeState(new[] { 1.0f, 1.0f, 1.0f }, trackedEntities: 64);
                var host = new CompositeHostHandler<TlBondBridge, NoHostOpHandler, SaMotionBridge>(new TlBondBridge(Tl), default, new SaMotionBridge(Sa));
                Session = new BondSession<HostKernels, CompositeHostHandler<TlBondBridge, NoHostOpHandler, SaMotionBridge>>(Bond, Loop, host, tl: Tl, sa: Sa, packHash: Live.Output.PackHash);
                Unit = Loop.Spawn(0);
                Context = BondContext.Empty(0);
                Context.Speaker = (uint)Unit;
                Context.Target = (uint)Unit;
            }

            public Verdict Say(string verb, int amount, int frames = 0, uint arg0 = 0)
            {
                var cmd = new BondCommand { Verb = (ushort)Live.VerbIndex(verb), Who = verb == "arm_reactor" ? Who.None : Who.MyTarget, Amount = amount, Presence = Has.Amount };
                if (frames != 0) { cmd.Frames = frames; cmd.Presence |= Has.Frames; }
                if (verb == "arm_reactor") { cmd.Arg0 = arg0; cmd.Presence = Has.Arg0; }
                Context.SubmitFrame = Bond.NextFrame;
                return Bond.Admit(ref cmd, ref Context, 0, 10000, Bond.NextFrame).Verdict;
            }

            public void ArmBoostWhenClipStarts(ushort clipEdge, int boost)
            {
                RuleDraft draft = default;
                Assert.Equal(RuleReason.None, draft.When(EdgeKind.ClipStart, clipEdge));
                Assert.Equal(RuleReason.None, draft.Then((ushort)Live.VerbIndex("boost_power"), boost, 60, EffectTo.Self));
                Assert.Equal(RuleReason.None, draft.Build(ref Live.Tables, out RuleSet rule));
                int reactor = Bond.DefineReactor(ref rule.On);
                Assert.True(reactor >= 0);
                Assert.Equal(Verdict.Accepted, Say("arm_reactor", 0, arg0: (uint)reactor));
                Run(1);
            }

            public void Run(int frames)
            {
                for (int i = 0; i < frames; i++) Session.Tick();
            }

            public int Power => Loop.Read(Unit, (int)Stat.Power);

            public void Dispose()
            {
                Session.Dispose();
                Tl.Dispose();
                Players.Dispose();
                Timelines.Dispose();
                Loop.Dispose();
                Live.Dispose();
            }
        }

        [Fact]
        public void AMotionStartIsNotHeardAsTheTimelineWithTheSameNumber()
        {
            using var p = new Playground();
            p.ArmBoostWhenClipStarts(1, 7);
            int before = p.Power;

            Assert.Equal(Verdict.Accepted, p.Say("play_motion", 1));
            p.Run(3);
            Assert.Equal(before, p.Power);

            Assert.Equal(Verdict.Accepted, p.Say("play_tl", 1, frames: 30));
            p.Run(3);
            Assert.Equal(before + 7, p.Power);
        }

        [Fact]
        public void AMotionStartIsHeardInTheMotionRange()
        {
            using var p = new Playground();
            p.ArmBoostWhenClipStarts(BondPorts.SaClipEdge(1), 5);
            int before = p.Power;

            Assert.Equal(Verdict.Accepted, p.Say("play_tl", 1, frames: 30));
            p.Run(3);
            Assert.Equal(before, p.Power);

            Assert.Equal(Verdict.Accepted, p.Say("play_motion", 1));
            p.Run(1);
            Assert.Contains(p.Session.ObservedEdges.ToArray(), e => e.Kind == EdgeKind.ClipStart && e.Id == BondPorts.SaClipEdge(1) && e.Slot == (uint)p.Unit);
            p.Run(2);
            Assert.Equal(before + 5, p.Power);
        }

        [Fact]
        public void MotionEdgeIdsStayInTheirRange()
        {
            Assert.Equal((ushort)0x8000, BondPorts.SaClipEdge(0));
            Assert.Equal((ushort)0xFFFE, BondPorts.SaClipEdge(0x7FFE));
            Assert.Equal(ushort.MaxValue, BondPorts.SaClipEdge(0x7FFF));
            Assert.False(BondPorts.IsSaClipEdge(255));
            Assert.True(BondPorts.IsSaClipEdge(0x8000));
            Assert.False(BondPorts.IsSaClipEdge(ushort.MaxValue));
        }
    }
}
