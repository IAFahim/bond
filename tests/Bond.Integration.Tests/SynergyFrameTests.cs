using System;
using Bond;
using Bond.Author;
using Bond.Gen;
using SA.Animation;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Tl;
using Xunit;
using Xunit.Abstractions;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(AllocationCollection.Name)]
    public unsafe class SynergyFrameTests
    {
        const int Units = 4096;
        const int Auras = 64;
        const int WarmFrames = 300;
        const int MeasuredFrames = 240;
        const int RewindFrames = 30;

        readonly ITestOutputHelper output;

        public SynergyFrameTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        struct Run
        {
            public ulong SvDigest;
            public ulong BondHash;
            public ulong GiLayer;
            public ulong TlTicks;
            public double SaTime;
            public int Health;
            public int Power;
            public long Fires;
            public long Dropped;
            public long WarmBytes;
            public SessionTimes Times;
            public string Replay;
        }

        [Fact]
        public void FourThousandUnitsRunSvTlGiSaAndBondInOneFrameWithNoWarmAllocationAndTheSameResultTwice()
        {
            Run first = PlayScript();
            Run second = PlayScript();

            Report(first);
            Assert.Equal(0L, first.WarmBytes);
            Assert.Equal(0L, second.WarmBytes);
            Assert.True(first.Replay.Length == 0, "rewinding " + RewindFrames + " frames and replaying differs in:" + first.Replay);
            Assert.Equal(16L * Units, first.Fires);
            Assert.Equal(0L, first.Dropped);
            Assert.True(first.TlTicks > 0UL && first.SaTime > 0.0 && first.GiLayer != 0UL, "a library did no work");
            Assert.Equal(first.SvDigest, second.SvDigest);
            Assert.Equal(first.BondHash, second.BondHash);
            Assert.Equal(first.GiLayer, second.GiLayer);
            Assert.Equal(first.TlTicks, second.TlTicks);
            Assert.Equal(first.SaTime, second.SaTime);
            Assert.Equal(first.Health, second.Health);
            Assert.Equal(first.Power, second.Power);
        }

        void Report(Run run)
        {
            output.WriteLine("sv={0:X16} bond={1:X16} gi={2:X16} tl={3:X16} sa={4:X16} health={5} power={6}",
                run.SvDigest, run.BondHash, run.GiLayer, run.TlTicks, BitConverter.DoubleToInt64Bits(run.SaTime), run.Health, run.Power);
            SessionTimes t = run.Times;
            output.WriteLine(
                "synergy units={0} frames={1} total={2:F1} us/frame: snapshots {3:F1}, bond apply {4:F1}, sv step {5:F1}, sv edges {6:F1}, tl {7:F1}, gi {8:F1}, sa {9:F1}, bond observe {10:F1}; warm alloc {11} B; fires {12}",
                Units, t.Frames, t.MicrosecondsPerFrame(t.Total), t.MicrosecondsPerFrame(t.Snapshots), t.MicrosecondsPerFrame(t.BondApply),
                t.MicrosecondsPerFrame(t.SvStep), t.MicrosecondsPerFrame(t.SvEdges), t.MicrosecondsPerFrame(t.TlAdvance),
                t.MicrosecondsPerFrame(t.GiStep), t.MicrosecondsPerFrame(t.SaStep), t.MicrosecondsPerFrame(t.BondObserve),
                run.WarmBytes, run.Fires);
        }

        static Run PlayScript()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 128;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            bondCfg.ChunkCount = Units / 64;
            bondCfg.Masks = 8;
            bondCfg.MaxOpsPerFrame = 4 * Units + 4096;

            var bond = BondLoop.Create(bondCfg, live.Tables);
            byte[] lib = TestArenaHelper.BuildMinimalLibrary(4, 120);
            using var tlWorld = new TimelineWorld(lib);
            using var players = new PlaybackTable(Units, 4);
            using var giOwner = new BorrowedGiHistory(Gi.World.New(), 64);
            byte giWorld = giOwner.World;
            byte giGrid = Gi.Grid.New(giWorld, 6, 0f, 0f, 64f);
            byte giLayer = Gi.Layer.New(giWorld);
            byte giStamp = Gi.Stamp.Box(giWorld, 3, 3, 25);
            try
            {
                using var tlState = new TlBridgeState(tlWorld, players, trackedEntities: Units, snapshotWindow: 64);
                using var giState = new GiBridgeState(giWorld, giGrid, giLayer, giStamp, areaId: 0, threshold: 10, defaultGain: 25, trackedEntities: Units, maxSources: Auras, snapshotWindow: 64, ownerHistory: giOwner);
                var saState = new SaBridgeState(new[] { 1.0f, 0.5f }, trackedEntities: Units, snapshotWindow: 64);
                var host = new CompositeHostHandler<TlBondBridge, GiBondBridge, SaMotionBridge>(
                    new TlBondBridge(tlState), new GiBondBridge(giState), new SaMotionBridge(saState));

                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = Units, Workers = 1 });
                using var session = new BondSession<HostKernels, CompositeHostHandler<TlBondBridge, GiBondBridge, SaMotionBridge>>(
                    bond, loop, host, tlState, giState, saState, fixedDeltaTime: 1f / 60f, packHash: live.Output.PackHash, maxEdges: 4 * Units);

                ushort maskId = bond.Masks.Acquire();
                ulong* everyone = bond.Masks.Words(maskId);
                for (int u = 0; u < Units; u++)
                {
                    int slot = loop.Spawn(0);
                    ChunkMask.Set(everyone, (uint)slot);
                    giState.SetEntityPosition(slot, (u & 63) + 0.5f, ((u >> 6) & 63) + 0.5f);
                    players.Start(slot, (ushort)(1 + (u & 3)), 0);
                }
                for (int a = 0; a < Auras; a++)
                    giState.PlaceOrUpdate((uint)a + 1, AuraX(a, 0), AuraY(a, 0), 25);

                ushort hitVerb = (ushort)live.VerbIndex("hit");
                ushort healVerb = (ushort)live.VerbIndex("heal");
                ushort armVerb = (ushort)live.VerbIndex("arm_reactor");
                live.Tables.Verbs[hitVerb].MaxTargets = Units;

                RuleDraft lowHealthHeals = default;
                Assert.Equal(RuleReason.None, lowHealthHeals.When(EdgeKind.EventEnter, (ushort)Event.LowHealth));
                Assert.Equal(RuleReason.None, lowHealthHeals.Then(healVerb, 30, 0, EffectTo.Self));
                Assert.Equal(RuleReason.None, lowHealthHeals.Build(ref live.Tables, out RuleSet rule));
                int reactor = bond.DefineReactor(ref rule.On);
                Assert.True(reactor >= 0);

                var ctx = BondContext.Empty(0);
                var arm = new BondCommand { Verb = armVerb, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)reactor };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref arm, ref ctx, 0, 10000, 0).Verdict);

                var run = new Run();
                const int End = WarmFrames + MeasuredFrames;
                long allocatedAtWarm = 0;
                while (bond.NextFrame < End)
                {
                    uint frame = bond.NextFrame;
                    if (frame == WarmFrames)
                    {
                        session.Times = default;
                        allocatedAtWarm = GC.GetAllocatedBytesForCurrentThread();
                    }
                    Say(bond, ref ctx, hitVerb, maskId, frame);
                    MoveTheHostsOwnPieces(giState, saState, frame);
                    session.Tick();
                }
                run.WarmBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedAtWarm;
                run.Times = session.Times;
                run.SvDigest = loop.LastDigest;
                run.BondHash = bond.StateHash();
                run.GiLayer = Gi.World.LayerHash(giOwner.World, giGrid, giLayer);
                run.TlTicks = TlTicks(players);
                run.SaTime = SaTimes(saState);
                run.Health = loop.Read(0, (int)Intrinsic.Health);
                run.Power = loop.Read(0, (int)Stat.Power);
                run.Fires = bond.Stats.Fires;
                run.Dropped = bond.Stats.DerivedDropped + bond.Stats.Suppressed;

                Assert.True(session.Rewind((uint)(End - RewindFrames)));
                bool rewound = Gi.World.LayerHash(giOwner.World, giGrid, giLayer) != run.GiLayer && TlTicks(players) != run.TlTicks;
                while (bond.NextFrame < End)
                {
                    MoveTheHostsOwnPieces(giState, saState, bond.NextFrame);
                    session.Tick();
                }
                run.Replay = (loop.LastDigest == run.SvDigest ? "" : " sv")
                    + (bond.StateHash() == run.BondHash ? "" : " bond")
                    + (Gi.World.LayerHash(giOwner.World, giGrid, giLayer) == run.GiLayer ? "" : " gi")
                    + (TlTicks(players) == run.TlTicks ? "" : " tl")
                    + (SaTimes(saState) == run.SaTime ? "" : " sa")
                    + (rewound ? "" : " nothing-went-back");
                return run;
            }
            finally
            {
                bond.Dispose();
            }
        }

        static void Say(BondLoop bond, ref BondContext ctx, ushort hitVerb, ushort maskId, uint frame)
        {
            if (frame % 30 != 10)
                return;
            ctx.SubmitFrame = frame;
            ctx.SetMask = maskId;
            var hit = new BondCommand { Verb = hitVerb, Who = Who.Set, Presence = Has.Amount, Amount = 30 };
            Verdict verdict = bond.Admit(ref hit, ref ctx, 0, 10000, frame).Verdict;
            if (verdict != Verdict.Accepted)
                throw new InvalidOperationException("the hit on every unit at frame " + frame + " was " + verdict);
        }

        static void MoveTheHostsOwnPieces(GiBridgeState giState, SaBridgeState saState, uint frame)
        {
            if (frame % 60 == 0)
            {
                ClipIndex clip = ClipIndex.At((int)(frame / 60 % 2), saState.Durations.Length);
                for (int u = 0; u < Units; u++)
                {
                    Span<ClipState> states = saState.StatesOf(u);
                    SA.Animation.Playback.Play(states, ref saState.CountRef(u), clip, PlayOptions.Default);
                }
            }
            for (int a = 0; a < Auras; a++)
                giState.MoveSource((uint)a + 1, AuraX(a, frame), AuraY(a, frame));
        }

        static float AuraX(int aura, uint frame) => (aura * 7 + frame / 4) % 60 + 2f;

        static float AuraY(int aura, uint frame) => (aura * 13 + frame / 6) % 60 + 2f;

        static ulong TlTicks(PlaybackTable players)
        {
            PlaybackView view = players.View;
            ulong sum = 0;
            for (int e = 0; e < Units; e++)
            {
                Tl.Playback* run = view.RunOf(e);
                for (int s = 0; s < view.SlotCountOf(e); s++)
                    sum = sum * 31 + run[s].Tick + ((ulong)run[s].Timeline << 32);
            }
            return sum;
        }

        static double SaTimes(SaBridgeState saState)
        {
            double sum = 0;
            for (int u = 0; u < Units; u++)
                sum += saState.NormalizedTime(u, 0) + 2 * saState.NormalizedTime(u, 1);
            return sum;
        }
    }
}
