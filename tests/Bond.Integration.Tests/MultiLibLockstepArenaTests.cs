using System;
using System.Text;
using Bond;
using Bond.Author;
using Bond.Gen;
using Gi;
using SA.Animation;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Tl;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(GiWorldsCollection.Name)]
    public unsafe class MultiLibLockstepArenaTests
    {
        static string TlRun(PlaybackTable players, int entity)
        {
            PlaybackView view = players.View;
            Tl.Playback* run = view.RunOf(entity);
            var text = view.CountOf(entity) + "x";
            for (int s = 0; s < view.CountOf(entity); s++)
                text += " " + run[s].Timeline + "@" + run[s].Tick + "/" + (int)run[s].Flags + "/" + run[s].Rate + "/" + run[s].Phase;
            return text;
        }

        [Fact]
        public void MultiLibrarySessionRewindAndReplayIsBitExactAcrossSvTlGiSaAndBond()
        {
            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;

            var bond = BondLoop.Create(bondCfg, live.Tables);
            byte[] lib = TestArenaHelper.BuildMinimalLibrary(4, 120);
            using var tlWorld = new TimelineWorld(lib);
            using var players = new PlaybackTable(64, 4);
            using var giOwner = new BorrowedGiHistory(Gi.World.New(), 256);
            byte giWorld = giOwner.World;
            byte giGrid = Gi.Grid.New(giWorld, 6, 0f, 0f, 64f);
            byte giLayer = Gi.Layer.New(giWorld);
            byte giStamp = Gi.Stamp.Box(giWorld, 3, 3, 25);

            try
            {
                using var tlState = new TlBridgeState(tlWorld, players, trackedEntities: 64);
                using var giState = new GiBridgeState(giWorld, giGrid, giLayer, giStamp, areaId: 0, threshold: 10, defaultGain: 25, trackedEntities: 64, ownerHistory: giOwner);
                var saState = new SaBridgeState(new[] { 1.0f, 0.5f }, trackedEntities: 64);

                var host = new CompositeHostHandler<TlBondBridge, GiBondBridge, SaMotionBridge>(
                    new TlBondBridge(tlState),
                    new GiBondBridge(giState),
                    new SaMotionBridge(saState));

                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions { EntityCapacity = 128, Workers = 1 });
                using var session = new BondSession<HostKernels, CompositeHostHandler<TlBondBridge, GiBondBridge, SaMotionBridge>>(
                    bond, loop, host, tlState, giState, saState, fixedDeltaTime: 1f / 60f, packHash: live.Output.PackHash);

                int slot0 = loop.Spawn(0); // dummy: Health=100, MaxHealth=100
                int slot1 = loop.Spawn(0);
                giState.SetEntityPosition(slot0, 16f, 16f);

                // Verify RuleDraft + RuleText write/parse round-trip and arm a reactive low-health self-heal rule
                ushort healVerb = (ushort)live.VerbIndex("heal");
                ushort hitVerb = (ushort)live.VerbIndex("hit");
                ushort boostVerb = (ushort)live.VerbIndex("boost_power");
                ushort tlVerb = (ushort)live.VerbIndex("play_tl");
                ushort giVerb = (ushort)live.VerbIndex("place_aura");
                ushort saVerb = (ushort)live.VerbIndex("play_motion");
                ushort armVerb = (ushort)live.VerbIndex("arm_reactor");

                RuleDraft draft = default;
                Assert.Equal(RuleReason.None, draft.When(EdgeKind.EventEnter, (ushort)Event.LowHealth));
                Assert.Equal(RuleReason.None, draft.IfPercent((ushort)Intrinsic.Health, Cmp.Lt, 25, (ushort)Stat.MaxHealth));
                Assert.Equal(RuleReason.None, draft.Then(healVerb, 30, 0, EffectTo.Self));
                Assert.Equal(RuleReason.None, draft.Build(ref live.Tables, out RuleSet rule));

                var names = new global::Bond.Gen.PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);
                Span<byte> textBuf = stackalloc byte[512];
                TextResult written = RuleText.Write(ref rule.On, textBuf, ref names);
                Assert.True(written.Ok);
                TextResult parsed = RuleText.Parse(textBuf.Slice(0, written.Position), ref names, out ReactorDef roundTripped);
                Assert.True(parsed.Ok);
                Assert.Equal(RuleReason.None, RuleForm.Canonical(ref roundTripped));
                Assert.True(RuleForm.Same(ref rule.On, ref roundTripped));

                int reactorId = bond.DefineReactor(ref rule.On);
                Assert.True(reactorId >= 0);

                // A second rule on an input edge: inputs are history too, so the rewind below must replay the press.
                RuleDraft onPress = default;
                Assert.Equal(RuleReason.None, onPress.When(EdgeKind.Input, 0));
                Assert.Equal(RuleReason.None, onPress.Then(boostVerb, 7, 20, EffectTo.Self));
                Assert.Equal(RuleReason.None, onPress.Build(ref live.Tables, out RuleSet pressRule));
                int pressId = bond.DefineReactor(ref pressRule.On);
                Assert.True(pressId >= 0);

                var ctx = BondContext.Empty(0);
                ctx.Speaker = (uint)slot1;
                ctx.Target = (uint)slot0;

                // Frame 0: arm reactor
                var armCmd = new BondCommand { Verb = armVerb, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)reactorId };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref armCmd, ref ctx, 0, 10000, 0).Verdict);
                var armPress = new BondCommand { Verb = armVerb, Who = Who.None, Presence = Has.Arg0, Arg0 = (uint)pressId };
                Assert.Equal(Verdict.Accepted, bond.Admit(ref armPress, ref ctx, 0, 10000, 0).Verdict);
                session.Tick();
                session.Tick(); // frame 1

                // Frame 2: admit sv stat grant, tl start, gi place, sa play, and physical hit (85 dmg -> Health=15 -> LowHealth)
                ctx.SubmitFrame = 2;
                ctx.PlaceX = 16;
                ctx.PlaceY = 16;

                var cBoost = new BondCommand { Verb = boostVerb, Who = Who.MyTarget, Presence = Has.Amount | Has.Frames, Amount = 12, Frames = 8 };
                var cTl = new BondCommand { Verb = tlVerb, Who = Who.MyTarget, Presence = Has.Amount | Has.Frames, Amount = 1, Frames = 10 };
                var cGi = new BondCommand { Verb = giVerb, Who = Who.MyTarget };
                var cSa = new BondCommand { Verb = saVerb, Who = Who.MyTarget, Presence = Has.Amount, Amount = 0 };
                var cHit = new BondCommand { Verb = hitVerb, Who = Who.MyTarget, Presence = Has.Amount, Amount = 85 };

                Assert.Equal(Verdict.Accepted, bond.Admit(ref cBoost, ref ctx, 0, 10000, 2).Verdict);
                Assert.Equal(Verdict.Accepted, bond.Admit(ref cTl, ref ctx, 0, 10000, 2).Verdict);
                Assert.Equal(Verdict.Accepted, bond.Admit(ref cGi, ref ctx, 0, 10000, 2).Verdict);
                Assert.Equal(Verdict.Accepted, bond.Admit(ref cSa, ref ctx, 0, 10000, 2).Verdict);
                Assert.Equal(Verdict.Accepted, bond.Admit(ref cHit, ref ctx, 0, 10000, 2).Verdict);

                int powerBefore = loop.Read(slot0, (int)Stat.Power);
                string midTl = null;
                while (bond.NextFrame < 15)
                {
                    if (bond.NextFrame == 5) session.InjectInputEdge(0, (uint)slot0);
                    session.Tick();
                    if (bond.NextFrame == 8) midTl = TlRun(players, slot0);
                }
                Assert.StartsWith("1x", midTl);
                Assert.Equal(powerBefore + 7, loop.Read(slot0, (int)Stat.Power));   // the press fired its rule (the +12 boost ran out at frame 10)

                // Verify all systems responded
                Assert.Equal(45, loop.Read(slot0, (int)Intrinsic.Health)); // 100 - 85 + 30 reactor heal
                Assert.True(bond.Stats.Fires >= 2);
                short giVal = Gi.World.QueryAt(giOwner.World, giGrid, giLayer, 16f, 16f);
                Assert.True(giVal > 0, $"Expected positive Gi influence at (16,16), got {giVal}");
                Assert.True(saState.NormalizedTime(slot0, 0) > 0f);

                ulong expectedBondHash = bond.StateHash();
                ulong expectedSvDigest = loop.LastDigest;
                short expectedGi = giVal;
                ulong expectedGiLayer = Gi.World.LayerHash(giOwner.World, giGrid, giLayer);
                float expectedSaTime = saState.NormalizedTime(slot0, 0);
                int expectedTlCount = players.View.CountOf(slot0);

                // Rewind back to frame 2 (undoes frame 2..14 across Bond, Sv, TL, Gi, SA)
                Assert.True(session.Rewind(2));
                Assert.Equal(100, loop.Read(slot0, (int)Intrinsic.Health));
                Assert.Equal(0, Gi.World.QueryAt(giOwner.World, giGrid, giLayer, 16f, 16f));

                // Replay identically to frame 15
                string replayedMidTl = null;
                while (bond.NextFrame < 15)
                {
                    session.Tick();
                    if (bond.NextFrame == 8) replayedMidTl = TlRun(players, slot0);
                }

                Assert.Equal(expectedBondHash, bond.StateHash());
                Assert.Equal(expectedSvDigest, loop.LastDigest);
                Assert.Equal(expectedGi, Gi.World.QueryAt(giOwner.World, giGrid, giLayer, 16f, 16f));
                Assert.Equal(expectedGiLayer, Gi.World.LayerHash(giOwner.World, giGrid, giLayer));
                Assert.Equal(expectedSaTime, saState.NormalizedTime(slot0, 0));
                Assert.Equal(expectedTlCount, players.View.CountOf(slot0));
                Assert.Equal(midTl, replayedMidTl);
            }
            finally
            {
                bond.Dispose();
            }
        }
    }
}
