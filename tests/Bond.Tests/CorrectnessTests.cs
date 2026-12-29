using System;
using System.Diagnostics;

namespace Bond.Tests
{
    static unsafe class CorrectnessTests
    {
        public static void ExpiryOrdersSelectedEntriesIncludingWheelCollisions()
        {
            T.Begin(nameof(ExpiryOrdersSelectedEntriesIncludingWheelCollisions));
            int* entries = stackalloc int[128];
            foreach (int count in new[] { 1, 15, 16, 17, 31, 64, 97, 128 })
            {
                for (int order = 0; order < 4; order++)
                {
                    Ledger ledger = Ledger.Create(count, 16);
                    try
                    {
                        var due = new System.Collections.Generic.List<uint>();
                        for (int i = 0; i < count; i++)
                        {
                            uint id = order == 0 ? (uint)(i + 1) : order == 1 ? uint.MaxValue - (uint)i
                                : order == 2 ? (uint)(i % 2 == 0 ? i / 2 + 1 : count - i / 2)
                                : unchecked((uint)i * 2654435761u + 1);
                            uint expire = i % 7 == 0 ? 36u : 20u;
                            var grant = new Grant { Id = id, Expire = expire };
                            T.Check(ledger.Open(ref grant, out _), "open");
                            if (expire == 20) due.Insert(0, id);
                        }
                        foreach (int max in new[] { 0, 1, 15, 16, 17, 47, count })
                        {
                            var expected = due.GetRange(0, Math.Min(max, due.Count));
                            expected.Sort();
                            T.Equal(expected.Count, ledger.Due(20, entries, max), "due count");
                            for (int j = 0; j < expected.Count; j++)
                                T.Equal(expected[j], ledger.At(entries[j])->Id, "same selected prefix in id order");
                        }
                    }
                    finally { ledger.Dispose(); }
                }
            }
        }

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

        public static void ASetupIsTakenExactlyWhenItsFramesFitTheWindow()
        {
            T.Begin(nameof(ASetupIsTakenExactlyWhenItsFramesFitTheWindow));
            using var rig = new Rig(4, BondConfig.Default);
            var rng = new Rng(0xBB5B4E7);
            int taken = 0, refused = 0, wouldWrap = 0;
            for (int n = 0; n < 3000; n++)
            {
                BondConfig config = BondConfig.Default;
                config.KeepBack = FrameCount(ref rng, config.Window);
                config.InputDelay = FrameCount(ref rng, config.Window);
                config.MaxDefer = FrameCount(ref rng, config.Window);
                long frames = (long)config.KeepBack + config.InputDelay + config.MaxDefer + 2;
                bool fits = config.KeepBack >= 1 && config.InputDelay >= 0 && config.MaxDefer >= 0 && frames <= config.Window;
                if (frames > int.MaxValue) wouldWrap++;
                bool accepted;
                try { BondLoop.Create(config, rig.Tables).Dispose(); accepted = true; }
                catch (ArgumentException) { accepted = false; }
                T.Equal(fits, accepted, "KeepBack " + config.KeepBack + ", InputDelay " + config.InputDelay + ", MaxDefer " + config.MaxDefer + ", Window " + config.Window);
                if (accepted) taken++; else refused++;
            }
            T.Check(taken > 500 && refused > 500 && wouldWrap > 300, "taken " + taken + ", refused " + refused + ", sums past int " + wouldWrap);
        }

        static int FrameCount(ref Rng rng, int window)
        {
            switch (rng.Below(4))
            {
                case 0: return rng.Range(-2, window / 3);
                case 1: return rng.Range(0, window / 4);
                case 2: return int.MaxValue - rng.Below(window);
                default: return rng.Chance(50) ? rng.Range(0, 3) : (1 << 30) + rng.Below(window);
            }
        }

        public static void OnceTargetsAreIndependentOfOtherArrivalOrder()
        {
            T.Begin(nameof(OnceTargetsAreIndependentOfOtherArrivalOrder));
            T.Equal(2u, Recipient(2, 3), "ascending input takes slot 2");
            T.Equal(2u, Recipient(3, 2), "descending input takes slot 2");
        }

        public static void ObserveRejectsOtherOutOfOrder()
        {
            T.Begin(nameof(ObserveRejectsOtherOutOfOrder));
            using var rig = new Rig(4, BondConfig.Default);
            var definition = new ReactorDef
            {
                Edge = EdgeKind.Input, Flags = ReactorFlags.Once, EffectCount = 1,
                E0 = new Effect { Verb = Rig.VHeal, Amount = 10, To = EffectTo.Other },
            };
            Arm(rig, rig.Bond.DefineReactor(ref definition));
            rig.Frame();
            Edge* edges = stackalloc Edge[2] { new Edge(EdgeKind.Input, 0, 0, 3), new Edge(EdgeKind.Input, 0, 0, 2) };
            var reader = new SvReader(rig.World);
            T.Check(!Edges.IsSorted(edges, 2), "Other is part of the order");
            T.Equal(FrameResult.EdgesNotSorted, rig.Bond.Observe(0, edges, 2, ref reader), "Observe uses the same order");
            T.Equal(0, rig.Bond.Derived.CountAt(1), "refusal discarded the tentative fire and disarm");
            Edge* scratch = stackalloc Edge[2];
            Edges.Sort(edges, 2, scratch);
            T.Equal(FrameResult.Ok, rig.Bond.Observe(0, edges, 2, ref reader), "sorted retry accepted");
            T.Equal(2u, rig.Bond.Derived.Op(rig.Bond.Derived.First(1))->Target, "once selected lowest Other");
        }

        static uint Recipient(uint first, uint second)
        {
            using var rig = new Rig(4, BondConfig.Default);
            var definition = new ReactorDef
            {
                Edge = EdgeKind.Input, EdgeId = 0, Flags = ReactorFlags.Once, EffectCount = 1,
                E0 = new Effect { Verb = Rig.VHeal, Amount = 10, To = EffectTo.Other },
            };
            int id = rig.Bond.DefineReactor(ref definition);
            rig.Say(Rig.Designer, Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)id), rig.Ctx());
            rig.InputEdges.Add(new Edge(EdgeKind.Input, 0, 0, first));
            rig.InputEdges.Add(new Edge(EdgeKind.Input, 0, 0, second));
            rig.Frame();
            return rig.Bond.Derived.Op(rig.Bond.Derived.First(1))->Target;
        }

        public static void HeldRuleClosesOnlyItsOwnGrant()
        {
            T.Begin(nameof(HeldRuleClosesOnlyItsOwnGrant));
            using var rig = new Rig(4, BondConfig.Default);
            rig.FillCauses();
            const ushort clip = 301;
            RuleDraft draft = default;
            draft.When(EdgeKind.ClipStart, clip);
            draft.IfValue(MiniSv.Health, Cmp.Gt, 75);
            draft.Then(Rig.VInvisible, to: EffectTo.Other);
            draft.HoldAs(Hold.While);
            T.Equal(RuleReason.None, draft.Build(ref rig.Tables, out RuleSet rule), "held rule builds");
            int id = rig.Bond.DefineReactor(ref rule.On);
            AdmitResult firstArm = rig.Say(Rig.Designer, Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)id), rig.Ctx());
            T.Equal(Verdict.Accepted, firstArm.Verdict, "first copy armed");
            Arm(rig, id);

            var manual = rig.SayTo(Rig.Designer, Rig.VInvisible, 2, frames: 100);
            rig.InputEdges.Add(new Edge(EdgeKind.ClipStart, clip, 0, 2));
            rig.InputEdges.Add(new Edge(EdgeKind.ClipStart, clip, 1, 2));
            rig.Frames(2);
            T.Equal(5, rig.Lane(2, MiniSv.Invisible), "manual and four held grants coexist on the same recipient");
            T.Equal(2, rig.Bond.Reactors.ArmedCount, "one arm per definition instance");

            uint owned = 0;
            Ledger ledger = rig.Bond.Ledger;
            for (int i = ledger.NextLive(0); i >= 0; i = ledger.NextLive(i + 1))
            {
                Grant* grant = ledger.At(i);
                if (grant->OwnerArmGrant == firstArm.FirstGrant && grant->TriggerSlot == 0) owned = grant->Id;
            }
            T.Check(owned != 0, "ledger retains the owner and the slot that opened the grant");
            Grant* ownedGrant = ledger.At(ledger.Find(owned));
            Grant stored = *ownedGrant;
            ulong originalHash = rig.Bond.StateHash();
            ownedGrant->TriggerSlot++;
            T.Check(originalHash != rig.Bond.StateHash(), "trigger slot is hashed");
            *ownedGrant = stored;
            ownedGrant->OwnerArmGrant++;
            T.Check(originalHash != rig.Bond.StateHash(), "arm grant is hashed");
            *ownedGrant = stored;

            var hit = rig.SayTo(Rig.Script, Rig.VHit, 0, amount: 35);
            T.Equal(Verdict.Accepted, hit.Verdict, "opening condition will become false");
            rig.InputEdges.Add(new Edge(EdgeKind.ClipEnd, clip, 0, 3));
            rig.Frames(2);
            T.Equal(65, rig.Health(0), "condition changed before the end fired");
            T.Equal(3, rig.Lane(2, MiniSv.Invisible), "only grants triggered on slot zero closed");
            T.Check(!rig.Bond.Ledger.IsLive(owned), "the first arm's exact grant closed");
            T.Check(rig.Bond.Ledger.IsLive(manual.FirstGrant), "manual id remains live");

            ulong hash = rig.Digest();
            T.Check(rig.Rewind(3), "rewind to pending held close");
            T.Check(rig.Bond.Ledger.IsLive(owned), "rewind reopens the exact id");
            rig.Frame();
            T.Equal(hash, rig.Digest(), "held close replays exactly");

            T.Equal(Verdict.Accepted, rig.Bond.Close(firstArm.FirstGrant, Rig.Designer, 4).Verdict, "disarm one copy");
            rig.Frame();
            T.Equal(2, rig.Lane(2, MiniSv.Invisible), "disarm releases only the first arm's remaining grant");
        }

        public static void StateHashIncludesMaskedGrantMembershipNotPoolId()
        {
            T.Begin(nameof(StateHashIncludesMaskedGrantMembershipNotPoolId));
            BondConfig config = BondConfig.Default;
            config.Masks = 4;
            config.ChunkCount = 2;
            using var a = new Rig(128, config);
            using var b = new Rig(128, config);
            using var secondWord = new Rig(128, config);
            using var equal = new Rig(128, config);
            a.Frame();
            b.Frame();
            secondWord.Frame();
            equal.Frame();
            ulong empty = a.Bond.StateHash();
            ushort pad = equal.Bond.Masks.Acquire();

            uint Open(Rig rig, uint first, uint second, out ushort id)
            {
                var masks = rig.Bond.Masks;
                id = masks.Acquire();
                ChunkMask.Set(masks.Words(id), first);
                ChunkMask.Set(masks.Words(id), second);
                var ctx = rig.Ctx(speaker: 1);
                ctx.SetMask = id;
                var result = rig.Say(Rig.Script, Rig.Cmd(Rig.VInvisible, Who.Set, frames: 3), ctx);
                T.Equal(Verdict.Accepted, result.Verdict, "masked grant accepted");
                T.Equal(2L, masks.Count(id), "two valid members");
                masks.Release(id);
                while (rig.World.Frame <= result.Frame) rig.Frame();
                T.Equal(1, rig.Bond.Ledger.LiveCount, "one live masked grant");
                return result.Frame;
            }

            uint frame = Open(a, 1, 65, out ushort idA);
            T.Equal(frame, Open(b, 2, 65, out ushort idB), "same command frame");
            T.Equal(frame, Open(secondWord, 1, 66, out ushort idSecond), "same command frame");
            T.Equal(frame, Open(equal, 1, 65, out ushort idEqual), "same command frame");
            T.Equal(idA, idB, "same local pool index");
            T.Equal(idA, idSecond, "same local pool index");
            T.Check(idA != idEqual, "equal membership occupies a different local pool index");
            equal.Bond.Masks.Release(pad);

            T.Equal(1, a.Lane(1, MiniSv.Invisible), "first target applied");
            T.Equal(0, b.Lane(1, MiniSv.Invisible), "different first-word member");
            T.Equal(1, b.Lane(2, MiniSv.Invisible), "replacement first-word member applied");
            T.Equal(1, a.Lane(65, MiniSv.Invisible), "second-word member applied");
            T.Equal(0, secondWord.Lane(65, MiniSv.Invisible), "different second-word member");
            T.Equal(1, secondWord.Lane(66, MiniSv.Invisible), "replacement second-word member applied");
            T.Equal(1, equal.Lane(1, MiniSv.Invisible), "equal membership applied");
            T.Equal(1, equal.Lane(65, MiniSv.Invisible), "equal second-word member applied");

            ulong hash = a.Bond.StateHash();
            T.Check(hash != b.Bond.StateHash(), "first-word membership changes StateHash");
            T.Check(hash != secondWord.Bond.StateHash(), "second-word membership changes StateHash");
            T.Equal(hash, equal.Bond.StateHash(), "pool id is not semantic state");

            var packet = new byte[4096];
            for (int i = 0; i < 256; i++)
            {
                a.Bond.StateHash();
                BondWire.WriteFrame(a.Bond, frame, 7, packet, out _);
            }

            ulong sum = 0;
            int size = 0;
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 4096; i++)
            {
                sum = unchecked(sum + a.Bond.StateHash());
                size = BondWire.WriteFrame(a.Bond, frame, 7, packet, out _);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            T.Equal(0L, bytes, "warm masked hash and wire allocate no managed bytes");
            T.Equal(unchecked(hash * 4096UL), sum, "warm masked hash remains stable");
            Span<BondOp> decoded = stackalloc BondOp[16];
            T.Check(BondWire.ReadFrame(packet.AsSpan(0, size), out uint readFrame, out ulong packHash, out ulong wireHash, decoded, out _), "wire still decodes");
            T.Equal(frame, readFrame, "wire frame unchanged");
            T.Equal(7UL, packHash, "wire pack hash unchanged");
            T.Equal(hash, wireHash, "wire carries semantic masked state hash");
            T.Check(a.Rewind(frame), "rewind grant open");
            T.Equal(empty, a.Bond.StateHash(), "mask absent before the opening frame");
            a.Frame();
            T.Equal(hash, a.Bond.StateHash(), "mask hash is exact on replay");
            a.Frames(3);
            b.Frames(3);
            secondWord.Frames(3);
            equal.Frames(3);
            T.Equal(0, a.Bond.Ledger.LiveCount, "grant expired");
            T.Equal(0, b.Bond.Ledger.LiveCount, "grant expired");
            T.Equal(0, secondWord.Bond.Ledger.LiveCount, "grant expired");
            T.Equal(0, equal.Bond.Ledger.LiveCount, "grant expired");
            T.Equal(empty, a.Bond.StateHash(), "expired set no longer part of state");
            T.Equal(empty, b.Bond.StateHash(), "expired set no longer part of state");
            T.Equal(empty, secondWord.Bond.StateHash(), "expired set no longer part of state");
            T.Equal(empty, equal.Bond.StateHash(), "expired set no longer part of state");
        }

        public static void HeldOnceWaitsForItsOwnEnd()
        {
            T.Begin(nameof(HeldOnceWaitsForItsOwnEnd));
            using var rig = new Rig(4, BondConfig.Default);
            var definition = new ReactorDef
            {
                Edge = EdgeKind.AreaEnter, EdgeId = 3, Flags = ReactorFlags.Held | ReactorFlags.Once,
                EffectCount = 1, E0 = new Effect { Verb = Rig.VInvisible },
            };
            Arm(rig, rig.Bond.DefineReactor(ref definition));
            rig.InputEdges.Add(new Edge(EdgeKind.AreaEnter, 3, 1));
            rig.Frames(2);
            rig.InputEdges.Add(new Edge(EdgeKind.AreaEnter, 3, 2));
            rig.InputEdges.Add(new Edge(EdgeKind.AreaLeave, 3, 2));
            rig.Frames(2);
            T.Equal(1, rig.Lane(1, MiniSv.Invisible), "first grant stays until its end");
            T.Equal(0, rig.Lane(2, MiniSv.Invisible), "later start never opens a grant");
            T.Equal(1, rig.Bond.Reactors.ArmedCount, "listener remains for the right end");
            rig.InputEdges.Add(new Edge(EdgeKind.AreaLeave, 3, 1));
            rig.Frames(2);
            T.Equal(0, rig.Lane(1, MiniSv.Invisible), "matching end closes the grant");
            T.Equal(0, rig.Bond.Reactors.ArmedCount, "matching end disarms once");
            ulong hash = rig.Digest();

            T.Check(rig.Rewind(1), "rewind before the first held grant opened");
            rig.Frames(3);
            T.Equal(1, rig.Lane(1, MiniSv.Invisible), "first grant was replayed");
            rig.InputEdges.Add(new Edge(EdgeKind.AreaLeave, 3, 1));
            rig.Frames(2);
            T.Equal(hash, rig.Digest(), "once state replays exactly");
        }

        public static void PhysicsEdgesFireAndCloseHeldGrants()
        {
            T.Begin(nameof(PhysicsEdgesFireAndCloseHeldGrants));
            using var rig = new Rig(4, BondConfig.Default);
            var onTouch = new ReactorDef
            {
                Edge = EdgeKind.ContactEnter, EdgeId = 2, Flags = ReactorFlags.Held,
                EffectCount = 1, E0 = new Effect { Verb = Rig.VInvisible },
            };
            var inTrigger = new ReactorDef
            {
                Edge = EdgeKind.TriggerEnter, EdgeId = 300, Flags = ReactorFlags.Held,
                EffectCount = 1, E0 = new Effect { Verb = Rig.VInvisible },
            };
            var onTriggerLeave = new ReactorDef
            {
                Edge = EdgeKind.TriggerLeave, EdgeId = 300,
                EffectCount = 1, E0 = new Effect { Verb = Rig.VInvisible },
            };
            T.Equal(EdgeKind.ContactLeave, RuleForm.EndOf(EdgeKind.ContactEnter), "a touch ends when contact leaves");
            T.Equal(EdgeKind.TriggerLeave, RuleForm.EndOf(EdgeKind.TriggerEnter), "a trigger ends when the body leaves");
            Arm(rig, rig.Bond.DefineReactor(ref onTouch));
            Arm(rig, rig.Bond.DefineReactor(ref inTrigger));
            Arm(rig, rig.Bond.DefineReactor(ref onTriggerLeave));
            rig.InputEdges.Add(new Edge(EdgeKind.ContactEnter, 2, 1, 3));
            rig.InputEdges.Add(new Edge(EdgeKind.TriggerEnter, 300, 2, 3));
            rig.Frames(2);
            T.Check((rig.Bond.Reactors.KindMask & (1 << (int)EdgeKind.TriggerLeave)) != 0, "the kind mask holds kinds past the eighth");
            T.Equal(1, rig.Lane(1, MiniSv.Invisible), "touching opens the held grant");
            T.Equal(1, rig.Lane(2, MiniSv.Invisible), "entering a trigger with an id past the direct table opens its grant");

            rig.InputEdges.Add(new Edge(EdgeKind.ContactLeave, 2, 1, 3));
            rig.Frames(2);
            T.Equal(0, rig.Lane(1, MiniSv.Invisible), "contact leaving closes the touch grant");
            T.Equal(1, rig.Lane(2, MiniSv.Invisible), "the trigger grant stays open");

            rig.InputEdges.Add(new Edge(EdgeKind.TriggerLeave, 300, 2, 3));
            rig.Frames(2);
            T.Equal(1, rig.Lane(2, MiniSv.Invisible), "leaving closes the held grant and fires the leave rule once");
            T.Equal(0L, rig.Bond.Stats.BadEdges, "no physics edge counts as bad");

            rig.InputEdges.Add(new Edge((EdgeKind)((int)EdgeKind.Count), 1, 3));
            rig.Frames(1);
            T.Equal(1L, rig.Bond.Stats.BadEdges, "a kind past the last is still refused");
        }

        public static void PyPortsHaveTheirOwnRange()
        {
            T.Begin(nameof(PyPortsHaveTheirOwnRange));
            for (int k = 0; k < 256; k++)
            {
                byte kind = (byte)k;
                int owners = (BondPorts.IsTl(kind) ? 1 : 0) + (BondPorts.IsGi(kind) ? 1 : 0) + (BondPorts.IsSa(kind) ? 1 : 0)
                           + (BondPorts.IsKernel(kind) ? 1 : 0) + (BondPorts.IsPy(kind) ? 1 : 0);
                T.Check(owners <= 1, "port " + k + " belongs to one library at most");
                if (k == BondPorts.WireControl || k >= BondPorts.CustomFirst) T.Check(owners == 0, "port " + k + " stays outside the libraries");
            }
            T.Check(BondPorts.IsPy(BondPorts.PyImpulse) && BondPorts.IsPy(BondPorts.PyTeleport) && BondPorts.IsPy(BondPorts.PyLast), "py's ports are py's");
            T.Check(!BondPorts.IsPy(103) && !BondPorts.IsPy(120), "and only those");
        }

        public static void HeldStartAndEndInTheSameFrame()
        {
            T.Begin(nameof(HeldStartAndEndInTheSameFrame));
            using var rig = new Rig(4, BondConfig.Default);
            var definition = new ReactorDef
            {
                Edge = EdgeKind.ClipStart, EdgeId = 4, Flags = ReactorFlags.Held,
                EffectCount = 1, E0 = new Effect { Verb = Rig.VInvisible },
            };
            Arm(rig, rig.Bond.DefineReactor(ref definition));
            rig.InputEdges.Add(new Edge(EdgeKind.ClipEnd, 4, 1));
            rig.InputEdges.Add(new Edge(EdgeKind.ClipStart, 4, 1));
            rig.Frames(2);
            T.Equal(0, rig.Lane(1, MiniSv.Invisible), "end closes the queued start in canonical order");
            T.Equal(1, rig.Bond.Ledger.LiveCount, "only the arm stays live");
        }

        public static void ImportedMaskedCloseKeepsFrameWeight()
        {
            T.Begin(nameof(ImportedMaskedCloseKeepsFrameWeight));
            BondConfig config = BondConfig.Default;
            config.ChunkCount = 1;
            config.Masks = 1;
            config.MaxOpsPerFrame = 2;
            config.MaxDefer = 0;
            using var original = new Rig(4, config);
            using var replica = new Rig(4, config);
            ulong bits = 3;
            var ctx = original.Ctx();
            ctx.SetMask = original.Bond.Masks.Acquire();
            *original.Bond.Masks.Words(ctx.SetMask) = bits;
            var outcome = original.Say(Rig.Designer, Rig.Cmd(Rig.VInvisible, Who.Set), ctx);
            T.Equal(Verdict.Accepted, outcome.Verdict, "masked grant accepted");
            original.Frame();
            var close = original.Bond.Close(outcome.FirstGrant, Rig.Designer, 1);
            T.Equal(Verdict.Accepted, close.Verdict, "close accepted");
            BondOp op = default;
            T.Equal(1, original.Bond.CopyInputFrame(1, &op, 1), "copy close before open");
            T.Equal(JournalAdd.Ok, replica.Bond.AddRemote(&op, 1), "import accepted");
            T.Equal(2, op.B, "resolved mask weight travels on the close");
            T.Equal(original.Bond.Input.WeightAt(1), replica.Bond.Input.WeightAt(1), "frame budgets agree");

            var export = original.Bond.Input;
            var packet = new byte[BondWire.ByteSize(1)];
            int length = BondWire.WriteFrame(original.Bond, 1, 7, packet, out int count);
            Span<BondOp> decoded = stackalloc BondOp[1];
            T.Equal(1, count, "one close on the wire");
            T.Equal(BondWireReadResult.Ok, BondWire.DecodeFrame(packet.AsSpan(0, length), out _, out _, out _, decoded, out _), "current wire version");
            T.Equal(op.B, decoded[0].B, "weight survives wire round-trip");

            ushort mask = replica.Bond.Masks.Acquire();
            T.Equal(ctx.SetMask, mask, "register the remote mask");
            *replica.Bond.Masks.Words(mask) = bits;
            BondOp* open = stackalloc BondOp[2];
            T.Equal(2, export.CopyFrame(0, open, 2), "copy the open after the close");
            T.Equal(JournalAdd.Ok, replica.Bond.AddRemote(open, 2), "open imported after close");
            original.Frame();
            replica.Frames(2);
            T.Equal(original.Digest(), replica.Digest(), "close-before-open replay matches");

            var rejected = op;
            rejected.Seq++;
            rejected.B = -1;
            T.Equal(JournalAdd.Invalid, replica.Bond.AddRemote(&rejected, 1), "negative close weight rejected");
        }

        static bool RejectInvalidSetup(BondTables tables, BondConfig config)
        {
            try { BondLoop.Create(config, tables).Dispose(); }
            catch (ArgumentOutOfRangeException e) { return e.ParamName == "ops"; }
            return false;
        }
    }
}
