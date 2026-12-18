using System;
using Bond;
using Bond.Gen;
using Bond.Integration.Tests.Generated;
using Bond.Lego;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(GiWorldsCollection.Name)]
    public unsafe class HostPortTests
    {
        const sbyte StampValue = 4;

        [Theory]
        [InlineData("KernelSetParam")]
        [InlineData("KernelTrigger")]
        [InlineData("WireControl")]
        [InlineData("77")]
        [InlineData("111")]
        public void AVerbOnAPortNoBridgeHandlesIsRefusedByTheGenerator(string port)
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            string speak = TestArenaHelper.BuildLegoSpeakJson();
            const string gi = "\"hostKind\": \"GiPlace\"";
            Assert.Contains(gi, speak);
            var cfg = BondPackConfig.Parse(speak.Replace(gi, "\"hostKind\": \"" + port + "\""));
            var refused = Assert.Throws<InvalidOperationException>(() => BondEmitter.Emit(plan, cfg));
            Assert.Contains("place_aura", refused.Message);
            Assert.Contains("no handler", refused.Message);
        }

        [Fact]
        public void APortOfTheHostsOwnAndAGiStampVerbAreAccepted()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            string speak = TestArenaHelper.BuildLegoSpeakJson();
            const string gi = "\"hostKind\": \"GiPlace\"";
            BondEmitter.Emit(plan, BondPackConfig.Parse(speak.Replace(gi, "\"hostKind\": \"200\"")));
            var stamp = BondEmitter.Emit(plan, BondPackConfig.Parse(speak.Replace(gi, "\"hostKind\": \"GiStamp\"")));
            Assert.Contains("VerbFlags)8", stamp.GeneratedBondTablesCode);
        }

        sealed class Arena : IDisposable
        {
            public readonly BondGeneratedTables Tables = new BondGeneratedTables();
            public readonly BondLoop Bond;
            public readonly FrameLoop<HostKernels> Loop;
            public readonly BondDriver<HostKernels, NoHostOpHandler> Driver;
            public readonly GiBridgeState Gi;
            public readonly int Unit;

            public Arena(bool withGi = true)
            {
                var (_, pack) = TestArenaHelper.LoadLegoPack();
                Bond = BondLoop.Create(BondConfig.Default, Tables.Tables);
                Loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
                Driver = new BondDriver<HostKernels, NoHostOpHandler>(Bond, Loop);
                Gi = GiBridgeState.WithOwnWorld(threshold: 1, defaultGain: 3, trackedEntities: 64, stampValue: StampValue);
                if (withGi) Driver.AddBridge(new GiHostBridge(Gi));
                Unit = Loop.Spawn(0);
                Gi.SetEntityPosition(Unit, 20.5f, 20.5f);
            }

            public void Port(SayVerb verb, byte port) => Tables.Tables.Verbs[(int)verb].HostKind = (OpKind)port;

            public AdmitResult SayAt(SayVerb verb, int x, int y, int amount = 0)
            {
                var cmd = new BondCommand { Verb = (ushort)verb, Who = Who.MyTarget };
                if (amount != 0) { cmd.Amount = amount; cmd.Presence |= Has.Amount; }
                var ctx = BondContext.Empty(Bond.NextFrame);
                ctx.Target = ctx.Speaker = ctx.Aimed = (uint)Unit;
                ctx.PlaceX = x;
                ctx.PlaceY = y;
                return Bond.Admit(ref cmd, ref ctx, 0, 10000, Bond.NextFrame);
            }

            public void Dispose()
            {
                Driver.Dispose();
                Loop.Dispose();
                Bond.Dispose();
                Tables.Dispose();
                Gi.Dispose();
            }
        }

        [Fact]
        public void AnOpNoBridgeTakesIsCountedWithItsPortAndVerb()
        {
            using var a = new Arena();
            Assert.True(a.Driver.HostTakes(BondPorts.GiPlace));
            Assert.False(a.Driver.HostTakes(BondPorts.KernelSetParam));
            Assert.Equal(Verdict.Accepted, a.SayAt(SayVerb.PlaceAura, 8, 8).Verdict);
            a.Driver.Tick();
            Assert.Equal(0L, a.Driver.UntakenOps);

            a.Port(SayVerb.PlaceAura, BondPorts.KernelSetParam);
            Assert.Equal(Verdict.Accepted, a.SayAt(SayVerb.PlaceAura, 8, 8).Verdict);
            a.Driver.Tick();
            Assert.Equal(1L, a.Driver.UntakenOps);
            Assert.Equal(BondPorts.KernelSetParam, a.Driver.LastUntakenKind);
            Assert.Equal((ushort)SayVerb.PlaceAura, a.Driver.LastUntakenVerb);
        }

        [Fact]
        public void WithNoBridgeAtAllAHostOpIsCountedNotLost()
        {
            using var a = new Arena(withGi: false);
            Assert.False(a.Driver.HostTakes(BondPorts.GiPlace));
            Assert.Equal(Verdict.Accepted, a.SayAt(SayVerb.PlaceAura, 8, 8).Verdict);
            a.Driver.Tick();
            Assert.Equal(1L, a.Driver.UntakenOps);
            Assert.Equal(BondPorts.GiPlace, a.Driver.LastUntakenKind);
        }

        [Fact]
        public void GiStampLeavesANewMarkEachTimeAndARewindReplaysTheSameField()
        {
            using var a = new Arena();
            a.Port(SayVerb.PlaceAura, BondPorts.GiStamp);
            a.Driver.Tick();
            Assert.Equal(Verdict.Accepted, a.SayAt(SayVerb.PlaceAura, 8, 8, 2).Verdict);
            a.Driver.Tick();
            Assert.Equal(Verdict.Accepted, a.SayAt(SayVerb.PlaceAura, 40, 40, 5).Verdict);
            a.Driver.Tick();
            a.Driver.Tick();
            Assert.Equal((short)(2 * StampValue), a.Gi.QueryAt(8.5f, 8.5f));
            Assert.Equal((short)(5 * StampValue), a.Gi.QueryAt(40.5f, 40.5f));
            Assert.Equal(0, a.Gi.UnknownOps);
            Assert.Equal(0L, a.Driver.UntakenOps);
            ulong field = Gi.World.LayerHash(a.Gi.WorldId, a.Gi.GridId, a.Gi.LayerId);

            Assert.True(a.Driver.RewindAndReplay(1, a.Bond.NextFrame, out _), a.Driver.RefusedBy);
            Assert.Equal(field, Gi.World.LayerHash(a.Gi.WorldId, a.Gi.GridId, a.Gi.LayerId));
            Assert.Equal((short)(2 * StampValue), a.Gi.QueryAt(8.5f, 8.5f));
        }

        [Fact]
        public void GiStampWithNoPlaceMarksItsUnitsPlace()
        {
            using var a = new Arena();
            a.Port(SayVerb.PlaceAura, BondPorts.GiStamp);
            var cmd = new BondCommand { Verb = (ushort)SayVerb.PlaceAura, Who = Who.MyTarget };
            var ctx = BondContext.Empty(a.Bond.NextFrame);
            ctx.Target = ctx.Speaker = ctx.Aimed = (uint)a.Unit;
            ctx.NoPlace = 1;
            Assert.Equal(Verdict.Accepted, a.Bond.Admit(ref cmd, ref ctx, 0, 10000, a.Bond.NextFrame).Verdict);
            a.Driver.Tick();
            a.Driver.Tick();
            Assert.Equal((short)(3 * StampValue), a.Gi.QueryAt(20.5f, 20.5f));
        }
    }
}
