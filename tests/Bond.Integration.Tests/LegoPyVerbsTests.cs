using System;
using System.Text;
using Bond;
using Bond.Gen;
using Py;
using Sv.Bond;
using Xunit;

namespace Bond.Integration.Tests
{
    [Collection(AllocationCollection.Name)]
    public unsafe class LegoPyVerbsTests
    {
        struct PySink : IOpSink
        {
            public PyBridgeState Py;

            public void Op(ref BondOp op)
            {
                if (op.Kind >= OpKind.HostFirst) Py.Handle(ref op, op.Target);
            }

            public void MaskedOp(ref BondOp op, ulong* words, int chunkCount) { }
        }

        static AdmitResult Say(BondLoop bond, LiveBondTables live, string verb, int amount, int frames, uint frame)
        {
            var ctx = BondContext.Empty(frame);
            ctx.Speaker = 0;
            ctx.Target = 0;
            ctx.Aimed = 0;
            var cmd = new BondCommand { Verb = (ushort)live.VerbIndex(verb), Who = live.Tables.Verbs[live.VerbIndex(verb)].WhoMask == 1 ? Who.None : Who.MyTarget };
            if (amount != 0) { cmd.Amount = amount; cmd.Presence |= Has.Amount; }
            if (frames != 0) { cmd.Frames = frames; cmd.Presence |= Has.Frames; }
            return bond.Admit(ref cmd, ref ctx, 0, 10000, frame);
        }

        [Fact]
        public void LegoPhysicsVerbsReachPyThroughTheirPortsAndGrantsGiveThemBack()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            using var live = LiveTables.Build(plan, cfg);
            Assert.Equal((OpKind)BondPorts.PyImpulse, live.Tables.Verbs[live.VerbIndex("launch")].HostKind);
            Assert.Equal(1, live.Tables.Verbs[live.VerbIndex("launch")].A);
            Assert.Equal(0, live.Tables.Verbs[live.VerbIndex("shove")].A);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 256;
            bondCfg.KeepBack = 64;
            bondCfg.InputDelay = 0;
            var bond = BondLoop.Create(bondCfg, live.Tables);
            using var py = PyBridgeState.WithOwnWorld(64, slots: 4, maxAnchors: 4);
            try
            {
                py.World->Gravity = default;
                int box = py.World->Shapes.AddBox(default, new V3(0.5f), Q.Identity);
                int body = py.World->AddDynamic(box, new Pose(Q.Identity, default), 1f, Filter.Default);
                py.BindSlot(0, body);
                py.SetAnchor(2, new Pose(Q.Identity, new V3(3f, 4f, 5f)));
                var sink = new PySink { Py = py };

                Assert.Equal(Verdict.Accepted, Say(bond, live, "launch", 3000, 0, 0).Verdict);
                Assert.Equal(Verdict.Accepted, Say(bond, live, "phase", 0, 2, 0).Verdict);
                Assert.Equal(Verdict.Accepted, Say(bond, live, "slow_time", 250, 2, 0).Verdict);
                bond.Apply(0, ref sink);
                Assert.Equal(3f, py.World->Motions.Ptr[body].Linear.y);
                Assert.True(py.IsDisabled(0));
                Assert.Equal(250, py.TimeScalePermille);

                Assert.Equal(Verdict.Accepted, Say(bond, live, "teleport", 2, 0, 1).Verdict);
                bond.Apply(1, ref sink);
                Assert.Equal(new V3(3f, 4f, 5f), py.World->Bodies.Ptr[body].Pose.pos);
                Assert.Equal(default, py.World->Motions.Ptr[body].Linear);

                for (uint f = 2; f < 4; f++) bond.Apply(f, ref sink);
                Assert.False(py.IsDisabled(0));
                Assert.Equal(1000, py.TimeScalePermille);
            }
            finally
            {
                bond.Dispose();
            }
        }

        [Fact]
        public void TouchAndTriggerRulesNameTheLegoGroundAndPad()
        {
            var (plan, _) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson(), TestArenaHelper.BuildLegoWordsJson());
            using var live = LiveTables.Build(plan, cfg);
            var names = new PackRuleNames(plan.Schema, cfg, live.Output.VerbIndexByName);

            Assert.True(RuleText.Parse(Encoding.UTF8.GetBytes("WHEN touch Ground starts THEN launch 2000"), ref names, out ReactorDef touch).Ok);
            Assert.Equal(EdgeKind.ContactEnter, touch.Edge);
            Assert.Equal(0u, touch.EdgeId);
            Assert.True(RuleText.Parse(Encoding.UTF8.GetBytes("WHEN trigger Pad entered THEN boost_power 50 for 120 frames"), ref names, out ReactorDef pad).Ok);
            Assert.Equal(EdgeKind.TriggerEnter, pad.Edge);
        }
    }
}
