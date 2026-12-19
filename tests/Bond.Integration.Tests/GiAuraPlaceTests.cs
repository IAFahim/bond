using System;
using Bond;
using Bond.Integration.Tests.Generated;
using Bond.Lego;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;
using SayVerb = Bond.Integration.Tests.Generated.SayVerb;

namespace Bond.Integration.Tests
{
    [Collection(GiWorldsCollection.Name)]
    public unsafe class GiAuraPlaceTests
    {
        const sbyte StampValue = 4;
        const float UnitX = 20.5f, UnitY = 20.5f;

        sealed class Arena : IDisposable
        {
            public readonly BondGeneratedTables Tables = new BondGeneratedTables();
            public readonly BondLoop Bond;
            public readonly FrameLoop<HostKernels> Loop;
            public readonly BondDriver<HostKernels, NoHostOpHandler> Driver;
            public readonly GiBridgeState Gi;
            public readonly int Unit;
            public readonly ushort PlaceAura;

            public Arena()
            {
                var (_, pack) = TestArenaHelper.LoadLegoPack();
                Bond = BondLoop.Create(BondConfig.Default, Tables.Tables);
                Loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                Driver = new BondDriver<HostKernels, NoHostOpHandler>(Bond, Loop);
                Gi = GiBridgeState.WithOwnWorld(threshold: 1, defaultGain: 3, trackedEntities: 64, stampValue: StampValue);
                Driver.AddBridge(new GiHostBridge(Gi, ownsState: true));
                Unit = Loop.Spawn(0);
                Gi.SetEntityPosition(Unit, UnitX, UnitY);
                PlaceAura = VerbNamed(SayVerb.PlaceAura);
            }

            public static ushort VerbNamed(SayVerb verb) => (ushort)verb;

            public AdmitResult Say(int amount, BondContext ctx)
            {
                var cmd = new BondCommand { Verb = PlaceAura, Who = Who.MyTarget };
                if (amount != 0) { cmd.Amount = amount; cmd.Presence |= Has.Amount; }
                ctx.SubmitFrame = Bond.NextFrame;
                ctx.Target = (uint)Unit;
                ctx.Speaker = (uint)Unit;
                ctx.Aimed = (uint)Unit;
                return Bond.Admit(ref cmd, ref ctx, 0, 10000, Bond.NextFrame);
            }

            public void Dispose()
            {
                Driver.Dispose();
                Loop.Dispose();
                Bond.Dispose();
                Tables.Dispose();
            }
        }

        static void StillWhereItWas(Arena a)
        {
            Assert.True(a.Gi.TryEntityPosition((uint)a.Unit, out float x, out float y));
            Assert.Equal((UnitX, UnitY), (x, y));
        }

        [Fact]
        public void ARuleAuraGoesOnItsTargetWithItsOwnGainAndLeavesTheTargetWhereItIs()
        {
            using var a = new Arena();
            RuleDraft rule = default;
            Assert.Equal(RuleReason.None, rule.When(EdgeKind.Input, 0));
            Assert.Equal(RuleReason.None, rule.Then(a.PlaceAura, 5, 0, EffectTo.Self));
            Assert.Equal(RuleReason.None, rule.Build(ref a.Tables.Tables, out RuleSet built));
            int reactor = a.Bond.DefineReactor(ref built.On);
            Assert.True(reactor >= 0);
            ushort arm = Arena.VerbNamed(SayVerb.ArmReactor);
            var ctx = BondContext.Empty(0);
            var armCmd = new BondCommand { Verb = arm, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)reactor };
            Assert.Equal(Verdict.Accepted, a.Bond.Admit(ref armCmd, ref ctx, 0, 10000, 0).Verdict);
            a.Driver.Tick();
            a.Driver.InjectInput(0, (uint)a.Unit);
            for (int i = 0; i < 4; i++) a.Driver.Tick();

            Assert.Equal((short)(5 * StampValue), a.Gi.QueryAt(UnitX, UnitY));
            Assert.Equal((short)0, a.Gi.QueryAt(0.5f, 0.5f));
            StillWhereItWas(a);
            Assert.Equal(0, a.Gi.AurasWithoutPlace);
        }

        [Fact]
        public void ASaidPlaceKeepsTheGainAndDoesNotMoveTheTarget()
        {
            using var a = new Arena();
            var ctx = BondContext.Empty(0);
            ctx.PlaceX = 40;
            ctx.PlaceY = 8;
            Assert.Equal(Verdict.Accepted, a.Say(7, ctx).Verdict);
            a.Driver.Tick();
            a.Driver.Tick();

            Assert.Equal((short)(7 * StampValue), a.Gi.QueryAt(40.5f, 8.5f));
            Assert.Equal((short)0, a.Gi.QueryAt(UnitX, UnitY));
            StillWhereItWas(a);
        }

        [Fact]
        public void NoPlaceMeansTheTargetsOwnPlaceAndNoAmountMeansTheDefaultGain()
        {
            using var a = new Arena();
            var ctx = BondContext.Empty(0);
            ctx.NoPlace = 1;
            Assert.Equal(Verdict.Accepted, a.Say(0, ctx).Verdict);
            a.Driver.Tick();
            a.Driver.Tick();

            Assert.Equal((short)(3 * StampValue), a.Gi.QueryAt(UnitX, UnitY));
            Assert.Equal((short)0, a.Gi.QueryAt(0.5f, 0.5f));
            StillWhereItWas(a);
        }

        [Fact]
        public void AGainOverGisLimitIsCountedAsClamped()
        {
            using var a = new Arena();
            var ctx = BondContext.Empty(0);
            ctx.NoPlace = 1;
            Assert.Equal(Verdict.Accepted, a.Say(40, ctx).Verdict);
            a.Driver.Tick();
            a.Driver.Tick();

            Assert.Equal((short)(GiBridgeState.MaxGain * StampValue), a.Gi.QueryAt(UnitX, UnitY));
            Assert.Equal(1, a.Gi.ClampedGains);
        }

        [Fact]
        public void AnAuraForAnUntrackedTargetIsCountedNotPutAtTheOrigin()
        {
            using var a = new Arena();
            int other = a.Loop.Spawn(0);
            var cmd = new BondCommand { Verb = a.PlaceAura, Who = Who.MyTarget };
            var ctx = BondContext.Empty(a.Bond.NextFrame);
            ctx.NoPlace = 1;
            ctx.Target = ctx.Speaker = ctx.Aimed = (uint)other;
            Assert.Equal(Verdict.Accepted, a.Bond.Admit(ref cmd, ref ctx, 0, 10000, a.Bond.NextFrame).Verdict);
            a.Driver.Tick();
            a.Driver.Tick();

            Assert.Equal(1, a.Gi.AurasWithoutPlace);
            Assert.Equal((short)0, a.Gi.QueryAt(0.5f, 0.5f));
        }

        [Fact]
        public void ASharedWorldIsLeftToItsOwnerToProcessAndARestorePutsBackOnlyBondsAuras()
        {
            byte world = Gi.World.New();
            try
            {
                byte grid = Gi.Grid.New(world, 6, 0f, 0f, 64f);
                byte layer = Gi.Layer.New(world);
                byte stamp = Gi.Stamp.Box(world, 1, 1, StampValue);
                var owners = Gi.World.Place(world, layer, 16.5f, 16.5f, stamp, 2, out var placed);
                Assert.Equal(Gi.World.WriteStatus.Applied, placed);
                Gi.World.Process(world);

                using var bridge = new GiBridgeState(world, grid, layer, stamp, threshold: 1, defaultGain: 3, trackedEntities: 8, snapshotWindow: 16, sharedWithOwner: true);
                int tick = Gi.World.Tick(world);
                bridge.Step(null);
                Assert.Equal(tick, Gi.World.Tick(world));

                bridge.CaptureSnapshot(0);
                bridge.PlaceOrUpdate(1, 40.5f, 40.5f, 5);
                bridge.CaptureSnapshot(1);
                bridge.PlaceOrUpdate(2, 8.5f, 8.5f, 6);
                bridge.SetGain(1, 1);
                Gi.World.Move(world, owners, 24.5f, 24.5f);
                Gi.World.Process(world);
                Assert.Equal((short)(6 * StampValue), bridge.QueryAt(8.5f, 8.5f));

                Assert.True(bridge.CanRestore(1));
                Assert.True(bridge.RestoreSnapshot(1));
                Gi.World.Process(world);
                Assert.Equal((short)(5 * StampValue), bridge.QueryAt(40.5f, 40.5f));
                Assert.Equal((short)0, bridge.QueryAt(8.5f, 8.5f));
                Assert.Equal((short)(2 * StampValue), bridge.QueryAt(24.5f, 24.5f));
                Assert.Equal(world, bridge.WorldId);

                Assert.True(bridge.RestoreSnapshot(0));
                Gi.World.Process(world);
                Assert.Equal((short)0, bridge.QueryAt(40.5f, 40.5f));
                Assert.Equal((short)(2 * StampValue), bridge.QueryAt(24.5f, 24.5f));

                bridge.PlaceOrUpdate(3, 40.5f, 40.5f, 5);
                Gi.World.Process(world);
                Assert.Equal((short)(5 * StampValue), bridge.QueryAt(40.5f, 40.5f));
                bridge.RemoveOwnSources();
                Gi.World.Process(world);
                Assert.Equal((short)0, bridge.QueryAt(40.5f, 40.5f));
                Assert.Equal((short)(2 * StampValue), bridge.QueryAt(24.5f, 24.5f));
            }
            finally
            {
                Gi.World.Free(world);
            }
        }

        [Fact]
        public void ASharedWorldThatTheOwnerRebuildsGetsBondsAurasBack()
        {
            byte first = Gi.World.New();
            byte second = Gi.World.New();
            try
            {
                byte grid = Gi.Grid.New(first, 6, 0f, 0f, 64f);
                byte layer = Gi.Layer.New(first);
                byte stamp = Gi.Stamp.Box(first, 1, 1, StampValue);
                using var bridge = new GiBridgeState(first, grid, layer, stamp, defaultGain: 3, trackedEntities: 8, snapshotWindow: 16, sharedWithOwner: true);
                bridge.PlaceOrUpdate(1, 40.5f, 40.5f, 5);

                byte grid2 = Gi.Grid.New(second, 6, 0f, 0f, 64f);
                byte layer2 = Gi.Layer.New(second);
                byte stamp2 = Gi.Stamp.Box(second, 1, 1, StampValue);
                bridge.Rebind(second, grid2, layer2, stamp2);
                Gi.World.Process(second);
                Assert.Equal(second, bridge.WorldId);
                Assert.Equal((short)(5 * StampValue), bridge.QueryAt(40.5f, 40.5f));
                Assert.Equal(0, bridge.RefusedPlaces);
            }
            finally
            {
                Gi.World.Free(first);
                Gi.World.Free(second);
            }
        }

        [Fact]
        public void ASharedWorldTakesNoOwnerHistory()
        {
            using var owner = new BorrowedGiHistory(Gi.World.New(), 4);
            Assert.Throws<ArgumentException>(() => new GiBridgeState(owner.World, 0, 0, 0, ownerHistory: owner, sharedWithOwner: true));
        }
    }
}
