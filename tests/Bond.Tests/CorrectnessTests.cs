using System;
using System.Diagnostics;

namespace Bond.Tests
{
    static unsafe class CorrectnessTests
    {
        static BondConfig SmallHistory()
        {
            BondConfig config = BondConfig.Default;
            config.KeepBack = 2;
            config.DepthFrames = 1;
            config.GrantReserve = 0;
            return config;
        }

        static int Define(Rig rig, Effect effect, ushort input = 0, ReactorFlags flags = ReactorFlags.None)
        {
            var def = new ReactorDef { Edge = EdgeKind.Input, EdgeId = input, EffectCount = 1, E0 = effect, Flags = flags };
            int id = rig.Bond.DefineReactor(ref def);
            T.Check(id >= 0, "definition accepted");
            return id;
        }

        static void Arm(Rig rig, int id)
        {
            T.Equal(Verdict.Accepted, rig.Say(Rig.Designer, Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)id), rig.Ctx()).Verdict, "arm accepted");
        }

        static void Press(Rig rig, ushort input = 0)
        {
            rig.InputEdges.Add(new Edge(EdgeKind.Input, input, 0));
            rig.Frame();
        }

        public static void RewindKeepsDerivedCapacity()
        {
            T.Begin(nameof(RewindKeepsDerivedCapacity));
            BondConfig config = SmallHistory();
            config.DerivedOps = 1;
            using var rig = new Rig(4, config);
            Arm(rig, Define(rig, new Effect { Verb = Rig.VHit, Amount = 10 }));
            Press(rig);
            rig.Frame();
            Press(rig);
            T.Equal(0, rig.Bond.Derived.WeightAt(3), "original reaction did not fit");
            rig.Frames(2);
            T.Equal(0, rig.Bond.Derived.Used, "old node evicted");
            T.Check(rig.Rewind(2), "rewind to the original pressure");
            Press(rig);
            T.Equal(0, rig.Bond.Derived.WeightAt(3), "replayed reaction still does not fit");
            rig.Frame();
            Press(rig);
            T.Equal(1, rig.Bond.Derived.WeightAt(5), "capacity returns at the same frame");
        }

        public static void RewindKeepsLedgerCapacity()
        {
            T.Begin(nameof(RewindKeepsLedgerCapacity));
            BondConfig config = SmallHistory();
            config.Grants = 2;
            using var rig = new Rig(4, config);
            Arm(rig, Define(rig, new Effect { Verb = Rig.VInvisible, Frames = 1 }));
            Press(rig);
            rig.Frame();
            Press(rig);
            rig.Frame();
            T.Equal(0, rig.Lane(0, MiniSv.Invisible), "original grant did not fit");
            rig.Frames(2);
            T.Equal(0, rig.Bond.Ledger.TombCount, "old tombstone purged");
            T.Check(rig.Rewind(3), "rewind to a frame with the tombstone");
            rig.Frame();
            T.Equal(0, rig.Lane(0, MiniSv.Invisible), "replayed grant still does not fit");
            Press(rig);
            rig.Frame();
            T.Equal(1, rig.Lane(0, MiniSv.Invisible), "the next grant fits after the release frame");
        }

        public static void RemoteOpForTheCompletedFrameIsLate()
        {
            T.Begin(nameof(RemoteOpForTheCompletedFrameIsLate));
            using var rig = new Rig(4, BondConfig.Default);
            rig.Frame();
            BondOp op = new BondOp { Frame = 0, Issuer = Rig.Designer, Seq = 7, Mask = BondIds.NoMask };
            T.Equal(JournalAdd.OkLate, rig.Bond.AddRemote(&op, 1), "frame zero already ran");
            op.Frame = 1;
            T.Equal(JournalAdd.Ok, rig.Bond.AddRemote(&op, 1), "frame one is next");
            T.Equal(0u, rig.Bond.Input.BaseFrame, "late classification did not evict anything");
        }

        public static void OnceFireAndDisarmShareCapacity()
        {
            T.Begin(nameof(OnceFireAndDisarmShareCapacity));
            foreach (ushort input in new ushort[] { 0, 512 })
            {
                BondConfig config = SmallHistory();
                config.DerivedOps = 3;
                using var rig = new Rig(4, config);
                Arm(rig, Define(rig, new Effect { Verb = Rig.VHit, Amount = 10 }, input: 1));
                var once = new ReactorDef
                {
                    Edge = EdgeKind.Input, EdgeId = input, Flags = ReactorFlags.Once, EffectCount = 2,
                    E0 = new Effect { Verb = Rig.VHit, Amount = 10 },
                    E1 = new Effect { Verb = Rig.VHit, Amount = 20 },
                };
                Arm(rig, rig.Bond.DefineReactor(ref once));
                int initialHealth = rig.Health(0);
                Press(rig, 1);
                Press(rig, input);
                rig.Frame();
                T.Equal(initialHealth - 10, rig.Health(0), "neither once effect fits with the disarm");
                T.Equal(2, rig.Bond.Reactors.ArmedCount, "once is still armed");
                rig.Frames(2);
                Press(rig, input);
                rig.Frame();
                T.Equal(initialHealth - 40, rig.Health(0), "both effects fire when all nodes fit");
                T.Equal(1, rig.Bond.Reactors.ArmedCount, "once is disarmed");
            }
        }

        public static void RejectedAdmissionsKeepTokensAndIds()
        {
            T.Begin(nameof(RejectedAdmissionsKeepTokensAndIds));
            BondConfig config = BondConfig.Default;
            config.RateBurst = 1;
            config.MaxOpsPerFrame = 1;
            config.MaxDefer = 0;
            using var rig = new Rig(4, config);
            var hit = Rig.Cmd(Rig.VHit, Who.MyTarget, amount: 10);
            T.Equal(Reason.LowConfidence, rig.Say(Rig.Dev, hit, rig.Ctx(target: 0), 2000).Reason, "low confidence");
            T.Equal(Verdict.Accepted, rig.Say(Rig.Dev, hit, rig.Ctx(target: 0)).Verdict, "token available for retry");
            T.Equal(Reason.FrameFull, rig.SayTo(Rig.Designer, Rig.VInvisible, 0, frames: 2).Reason, "frame is full");
            rig.Frame();
            var accepted = rig.SayTo(Rig.Designer, Rig.VInvisible, 0, frames: 2);
            T.Equal(Verdict.Accepted, accepted.Verdict, "retry accepted");
            T.Equal(0u, accepted.Seq, "first sequence");
            T.Equal(((uint)Rig.Designer << 23) | 1u, accepted.FirstGrant, "first grant");
        }

        public static void FullFrameKeepsPendingConfirmation()
        {
            T.Begin(nameof(FullFrameKeepsPendingConfirmation));
            BondConfig config = BondConfig.Default;
            config.MaxOpsPerFrame = 1;
            config.MaxDefer = 0;
            using var rig = new Rig(4, config);
            T.Equal(Verdict.Accepted, rig.SayTo(Rig.Designer, Rig.VHit, 0, amount: 10).Verdict, "frame filled");
            var cmd = Rig.Cmd(Rig.VInvisible, Who.MyTarget, frames: 2);
            var pending = rig.Say(Rig.Player, cmd, rig.Ctx(target: 1), 2000);
            T.Equal(Verdict.NeedsConfirm, pending.Verdict, "request pending");
            T.Equal(Reason.FrameFull, rig.Bond.Confirm(Rig.Player, 0).Reason, "first confirm cannot fit");
            T.Check(rig.Bond.HasPending(Rig.Player, 0), "failed confirm still pending");
            rig.Frame();
            var confirmed = rig.Bond.Confirm(Rig.Player, 1);
            T.Equal(Verdict.Accepted, confirmed.Verdict, "confirm can be retried");
            T.Equal(pending.FirstGrant, confirmed.FirstGrant, "read-back grant preserved");
            T.Equal(pending.Target0, confirmed.Target0, "read-back target preserved");
        }

        public static void QueuedDerivedArmKeepsItsDefinition()
        {
            T.Begin(nameof(QueuedDerivedArmKeepsItsDefinition));
            using var rig = new Rig(4, SmallHistory());
            int target = Define(rig, new Effect { Verb = Rig.VHit, Amount = 10 }, input: 1);
            Arm(rig, Define(rig, new Effect { Verb = Rig.VArm, Arg0 = (uint)target }));
            Press(rig);
            T.Check(!rig.Bond.UndefineReactor(target), "queued derived arm still refers to its definition");
            rig.Frame();
            T.Equal(2, rig.Bond.Reactors.ArmedCount, "both original definitions are armed");
        }

        public static void ReserveDoesNotBlockCommandsWithoutGrants()
        {
            T.Begin(nameof(ReserveDoesNotBlockCommandsWithoutGrants));
            BondConfig config = SmallHistory();
            config.Grants = 2;
            config.GrantReserve = 1;
            using var rig = new Rig(4, config);
            Arm(rig, Define(rig, new Effect { Verb = Rig.VInvisible }));
            Press(rig);
            rig.Frame();
            T.Equal(0, rig.Bond.Ledger.FreeCount, "reactor used the reserve");
            T.Equal(Verdict.Accepted, rig.SayTo(Rig.Designer, Rig.VHit, 0, amount: 10).Verdict, "hit needs no grant");
            var heal = Rig.Cmd(Rig.VHeal, Who.MyTarget, amount: 10);
            T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Player, heal, rig.Ctx(target: 0), 2000).Verdict, "heal needs confirmation");
            T.Equal(Verdict.Accepted, rig.Bond.Confirm(Rig.Player, 2).Verdict, "heal needs no grant");
            T.Equal(Verdict.Accepted, rig.SayTo(Rig.Designer, Rig.VRevokeInvisible, 0).Verdict, "revoke needs no grant");
            T.Equal(Reason.LedgerFull, rig.SayTo(Rig.Designer, Rig.VInvisible, 1).Reason, "grant still needs capacity");
        }

        public static void InvalidSetupDoesNotAllocateJournals()
        {
            T.Begin(nameof(InvalidSetupDoesNotAllocateJournals));
            using var rig = new Rig(4, BondConfig.Default);
            using var process = Process.GetCurrentProcess();
            BondConfig config = BondConfig.Default;
            config.DerivedOps = 0;
            config.JournalOps = 1 << 20;
            T.Check(RejectInvalidSetup(rig.Tables, config), "invalid journal config is rejected");
            process.Refresh();
            long before = process.WorkingSet64;
            bool rejected = true;
            for (int i = 0; i < 4; i++)
                rejected &= RejectInvalidSetup(rig.Tables, config);
            process.Refresh();
            T.Check(rejected, "every attempt rejected");
            T.Check(process.WorkingSet64 - before < 64L * 1024 * 1024, "failed attempts did not retain their native journals");
        }

        static bool RejectInvalidSetup(BondTables tables, BondConfig config)
        {
            try { BondLoop.Create(config, tables).Dispose(); }
            catch (ArgumentOutOfRangeException e) { return e.ParamName == "ops"; }
            return false;
        }
    }
}
