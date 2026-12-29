using System;
using System.Collections.Generic;

namespace Bond.Tests
{
    static unsafe class ScenarioTests
    {
        static ReactorDef Reactor(EdgeKind edge, ushort edgeId, Effect effect, ClassKind cls = ClassKind.Any, uint classArg = 0,
                                  ReactorFlags flags = ReactorFlags.None)
        {
            ReactorDef d = default;
            d.Edge = edge; d.EdgeId = edgeId; d.Class = cls; d.ClassArg = classArg; d.Flags = flags;
            d.EffectCount = 1; d.E0 = effect;
            return d;
        }

        static uint Arm(Rig rig, ref ReactorDef def, int frames = 0, ushort issuer = Rig.Designer)
        {
            int id = rig.Bond.DefineReactor(ref def);
            T.Check(id >= 0, "reactor definition accepted");
            AdmitResult r = rig.Say(issuer, Rig.Cmd(Rig.VArm, Who.None, frames: frames, arg0: (uint)id), rig.Ctx());
            T.Equal(Verdict.Accepted, r.Verdict, "arm accepted");
            return r.FirstGrant;
        }

        public static void Stat_grant_lasts_exactly_its_frames()
        {
            T.Begin("stat grant with a duration");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.Frames(3);
                T.Equal(500, rig.Speed(5), "base speed");
                AdmitResult r = rig.SayTo(Rig.Dev, Rig.VSpeed, 5, amount: 2000, frames: 10);
                T.Equal(Verdict.Accepted, r.Verdict, "accepted");
                T.Equal(3u, r.Frame, "stamped with the frame about to run");
                T.Equal(1, r.Grants, "one grant");
                T.Equal(500, rig.Speed(5), "nothing happens before the frame runs");
                rig.Frame();
                T.Equal(600, rig.Speed(5), "500 + 20% = 600");
                T.Equal(500, rig.Speed(6), "other units untouched");
                T.Equal(1, rig.Bond.Ledger.LiveCount, "one live grant");
                rig.Frames(9);
                T.Equal(600, rig.Speed(5), "still on in its 10th frame");
                rig.Frame();
                T.Equal(500, rig.Speed(5), "back to base after exactly 10 frames");
                T.Equal(0, rig.Bond.Ledger.LiveCount, "no live grant");
                T.Equal(0, rig.World.ActiveStatOps, "the stat op is gone from the world");
                T.Equal(1L, rig.Bond.Stats.GrantsExpired, "one expiry");

                rig.SayTo(Rig.Dev, Rig.VSpeed, 5, amount: 2000);
                rig.SayTo(Rig.Dev, Rig.VSpeed, 5, amount: 1000, frames: 2);
                rig.Frame();
                T.Equal(650, rig.Speed(5), "500 * (1 + 20% + 10%)");
                rig.Frames(2);
                T.Equal(600, rig.Speed(5), "the timed one is off, the other stays");
                rig.SayTo(Rig.Dev, Rig.VSpeed, 5, amount: 150, arg0: MiniSv.Added);
                rig.Frame();
                T.Equal(780, rig.Speed(5), "(500 + 150) * 1.2");
            }
        }

        public static void Flag_grant_and_its_edges()
        {
            T.Begin("flag grant with a duration");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.Frames(2);
                AdmitResult r = rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me, frames: 5), rig.Ctx(speaker: 7));
                T.Equal(Verdict.Accepted, r.Verdict, "accepted");
                T.Equal(7u, r.Target0, "'me' is the speaker");
                rig.Frame();
                T.Equal(1, rig.Lane(7, MiniSv.Invisible), "counter is 1");
                T.Check(rig.World.Level(7, MiniSv.EvInvisible), "the event level is on");
                rig.Frames(4);
                T.Equal(1, rig.Lane(7, MiniSv.Invisible), "on for 5 frames");
                rig.Frame();
                T.Equal(0, rig.Lane(7, MiniSv.Invisible), "counter back to 0");
                T.Check(!rig.World.Level(7, MiniSv.EvInvisible), "the event level is off");

                rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 7));
                rig.Say(Rig.Player2, Rig.Cmd(Rig.VInvisible, Who.MyTarget, frames: 3), rig.Ctx(speaker: 8, target: 7));
                rig.Frame();
                T.Equal(2, rig.Lane(7, MiniSv.Invisible), "two holders");
                rig.Frames(3);
                T.Equal(1, rig.Lane(7, MiniSv.Invisible), "one left");
                T.Check(rig.World.Level(7, MiniSv.EvInvisible), "still invisible");
            }
        }

        public static void Revoke_undo_and_stop_switch()
        {
            T.Begin("revoke, undo, revoke all");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.Frame();
                T.Equal(Reason.NothingToRevoke, rig.Say(Rig.Dev, Rig.Cmd(Rig.VUndo, Who.None), rig.Ctx()).Reason, "nothing to undo yet");

                rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 7));
                rig.Frame();
                T.Equal(1, rig.Lane(7, MiniSv.Invisible), "invisible");
                AdmitResult revoke = rig.SayTo(Rig.Player2, Rig.VRevokeInvisible, 7);
                T.Equal(Verdict.Accepted, revoke.Verdict, "revoke accepted");
                rig.Frame();
                T.Equal(0, rig.Lane(7, MiniSv.Invisible), "revoked");
                T.Equal(Reason.NothingToRevoke, rig.SayTo(Rig.Player2, Rig.VRevokeInvisible, 7).Reason, "nothing left to revoke");

                BondContext selection = rig.Ctx();
                selection.SelectionCount = 3;
                selection.Selection[0] = 20; selection.Selection[1] = 21; selection.Selection[2] = 22;
                AdmitResult three = rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.Selection, amount: 2000), selection);
                T.Equal(3, three.Grants, "one grant per selected unit");
                rig.SayTo(Rig.Dev, Rig.VSpeed, 30, amount: 1000);
                rig.Frame();
                T.Equal(600, rig.Speed(21), "selection buffed");
                T.Equal(550, rig.Speed(30), "single buffed");
                rig.SayTo(Rig.Dev, Rig.VHeal, 30, amount: 5);
                rig.Frame();
                rig.Say(Rig.Dev, Rig.Cmd(Rig.VUndo, Who.None), rig.Ctx());
                rig.Frame();
                T.Equal(500, rig.Speed(30), "undo took the last grant");
                T.Equal(600, rig.Speed(21), "the earlier command still stands");
                rig.Say(Rig.Dev, Rig.Cmd(Rig.VUndo, Who.None), rig.Ctx());
                rig.Frame();
                T.Equal(500, rig.Speed(20), "second undo took all three");
                T.Equal(500, rig.Speed(22), "second undo took all three");

                AdmitResult timed = rig.SayTo(Rig.Dev, Rig.VSpeed, 33, amount: 3000);
                rig.Frame();
                T.Equal(650, rig.Speed(33), "granted");
                T.Equal(Reason.IssuerNotAllowed, rig.Bond.Close(timed.FirstGrant, Rig.Player, rig.World.Frame).Reason, "only a trusted issuer may close by id");
                T.Equal(Verdict.Accepted, rig.Bond.Close(timed.FirstGrant, Rig.Script, rig.World.Frame).Verdict, "closed by id");
                rig.Frame();
                T.Equal(500, rig.Speed(33), "taken back");
                T.Equal(Reason.NothingToRevoke, rig.Bond.Close(timed.FirstGrant, Rig.Script, rig.World.Frame).Reason, "a grant closes once");

                rig.SayTo(Rig.Dev, Rig.VSpeed, 40, amount: 1000);
                rig.SayTo(Rig.Player, Rig.VVulnerable, 40);
                rig.Frame();
                T.Equal(Reason.NothingToRevoke, rig.SayTo(Rig.Player2, Rig.VRevokeAny, 40).Reason, "may not revoke someone else's grants");
                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player, Rig.VRevokeAny, 40).Verdict, "may revoke its own");
                rig.Frame();
                T.Equal(0, rig.Lane(40, MiniSv.Vulnerable), "own grant revoked");
                T.Equal(550, rig.Speed(40), "the dev's grant is untouched");
                rig.Say(Rig.Designer, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Dev), rig.Ctx());
                rig.Frame();
                T.Equal(500, rig.Speed(40), "revoke all for the dev");
                T.Equal(0, rig.Bond.Ledger.LiveCount, "ledger empty");

            }
        }

        public static void Shadowing_a_direct_close_never_journals_it()
        {
            T.Begin(nameof(Shadowing_a_direct_close_never_journals_it));
            foreach (Mode allowed in new[] { Mode.Auto, Mode.Suggest })
            {
                using (Rig rig = new Rig(128, BondConfig.Default))
                {
                    rig.Frame();
                    AdmitResult active = rig.SayTo(Rig.Script, Rig.VInvisible, 1);
                    AdmitResult queued = rig.SayTo(Rig.Script, Rig.VInvisible, 2);
                    AdmitResult timed = rig.SayTo(Rig.Script, Rig.VInvisible, 3, frames: 2);
                    T.Equal(Verdict.Accepted, active.Verdict, "active grant accepted");
                    T.Equal(Verdict.Accepted, queued.Verdict, "second grant accepted");
                    T.Equal(Verdict.Accepted, timed.Verdict, "timed grant accepted");
                    rig.Frame();
                    T.Equal(1, rig.Lane(1, MiniSv.Invisible), "active grant applied");
                    T.Equal(1, rig.Lane(2, MiniSv.Invisible), "second grant applied");
                    T.Equal(1, rig.Lane(3, MiniSv.Invisible), "timed grant applied");
                    T.Equal(Verdict.Accepted, rig.Bond.Close(queued.FirstGrant, Rig.Script, rig.World.Frame).Verdict, "close already admitted");

                    rig.Bond.Mode = Mode.Shadow;
                    int used = rig.Bond.Input.Used;
                    BondStats stats = rig.Bond.Stats;
                    AdmitResult shadow = rig.Bond.Close(active.FirstGrant, Rig.Script, rig.World.Frame);
                    T.Equal(Verdict.Shadowed, shadow.Verdict, "a direct close reports but does not apply in shadow");
                    T.Equal(Reason.None, shadow.Reason, "shadow is not a rejection");
                    T.Equal(active.FirstGrant, shadow.FirstGrant, "reports the same grant");
                    T.Equal(1, shadow.Ops, "reports one close");
                    T.Equal(1u, shadow.Target0, "reports the same target");
                    T.Equal(used, rig.Bond.Input.Used, "shadow adds no journal entry");
                    T.Equal(stats.Shadowed + 1, rig.Bond.Stats.Shadowed, "shadow is counted");
                    T.Equal(stats.Admitted, rig.Bond.Stats.Admitted, "shadow is not an admission");
                    T.Equal(Reason.IssuerNotAllowed, rig.Bond.Close(active.FirstGrant, Rig.Player, rig.World.Frame).Reason, "shadow still validates trusted issuer");
                    T.Equal(Reason.NothingToRevoke, rig.Bond.Close(0, Rig.Script, rig.World.Frame).Reason, "shadow still validates live grant");
                    rig.Frame();
                    T.Equal(1, rig.Lane(1, MiniSv.Invisible), "shadow did not close the grant");
                    T.Check(rig.Bond.Ledger.IsLive(active.FirstGrant), "grant remains live");
                    T.Equal(0, rig.Lane(2, MiniSv.Invisible), "previously journaled close still applies");
                    rig.Frame();
                    T.Equal(0, rig.Lane(3, MiniSv.Invisible), "automatic expiry still runs in shadow");
                    T.Equal(stats.GrantsExpired + 1, rig.Bond.Stats.GrantsExpired, "timed expiry counted");

                    rig.Bond.Mode = Mode.Off;
                    T.Equal(Reason.Disabled, rig.Bond.Close(active.FirstGrant, Rig.Script, rig.World.Frame).Reason, "off remains disabled");
                    rig.Bond.Mode = allowed;
                    AdmitResult close = rig.Bond.Close(active.FirstGrant, Rig.Script, rig.World.Frame);
                    T.Equal(Verdict.Accepted, close.Verdict, "trusted close works after leaving shadow");
                    T.Equal(shadow.Seq, close.Seq, "shadow did not consume the sequence");
                    rig.Frame();
                    T.Equal(0, rig.Lane(1, MiniSv.Invisible), "only the real close applies");
                    T.Equal(Reason.NothingToRevoke, rig.Bond.Close(active.FirstGrant, Rig.Script, rig.World.Frame).Reason, "closed once");
                }
            }
        }

        public static void Revoke_all_goes_oldest_first()
        {
            T.Begin("revoke all in chunks");
            BondConfig config = BondConfig.Default;
            config.KeepBack = 2;
            using (Rig rig = new Rig(256, config))
            {
                rig.Frame();
                var ids = new List<uint>();
                for (uint i = 0; i < 80; i++) ids.Add(rig.SayTo(Rig.Dev, Rig.VSpeed, i, amount: 1000).FirstGrant);
                rig.Frame();
                for (int i = 0; i < 30; i++) rig.Bond.Close(ids[i], Rig.Script, rig.World.Frame);
                rig.Frames(6);
                for (uint i = 80; i < 130; i++) ids.Add(rig.SayTo(Rig.Dev, Rig.VSpeed, i, amount: 1000).FirstGrant);
                rig.Frame();
                T.Equal(100, rig.Bond.Ledger.LiveCount, "100 live grants");

                AdmitResult chunk = rig.Say(Rig.Designer, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Dev), rig.Ctx());
                T.Equal(Reason.More, chunk.Reason, "more than one command's worth");
                T.Equal(64, chunk.Ops, "64 closes in the first chunk");
                rig.Frame();
                T.Equal(36, rig.Bond.Ledger.LiveCount, "36 left");
                bool oldestFirst = true;
                for (int i = 0; i < 130; i++) oldestFirst &= rig.Bond.Ledger.IsLive(ids[i]) == (i >= 94);
                T.Check(oldestFirst, "the 64 oldest live grants were closed; the 36 newest are left");

                chunk = rig.Say(Rig.Designer, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Dev), rig.Ctx());
                T.Equal(Reason.None, chunk.Reason, "the second chunk finishes it");
                T.Equal(36, chunk.Ops, "36 closes");
                rig.Frame();
                T.Equal(0, rig.Bond.Ledger.LiveCount, "ledger empty");
                T.Equal(500, rig.Speed(129), "all taken back");
            }
        }

        public static void Jump_while_sliding()
        {
            T.Begin("jump while sliding");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                const ushort Jump = 7;
                const ushort Sliding = MiniSv.Vulnerable;

                ReactorDef rule = default;
                rule.Edge = EdgeKind.Input; rule.EdgeId = Jump;
                rule.CondCount = 1; rule.C0 = Cond.Value(Sliding, Cmp.Gt, 0);
                rule.EffectCount = 1; rule.E0 = new Effect(Rig.VXyz, frames: 12);
                Arm(rig, ref rule);
                rig.Frame();

                rig.InputEdges.Add(new Edge(EdgeKind.Input, Jump, 5));
                rig.Frames(2);
                T.Equal(0, rig.Lane(5, MiniSv.CanXyz), "a jump while not sliding does nothing");

                AdmitResult slide = rig.SayTo(Rig.Script, Rig.VVulnerable, 5);
                rig.Frame();
                rig.InputEdges.Add(new Edge(EdgeKind.Input, Jump, 5));
                rig.InputEdges.Add(new Edge(EdgeKind.Input, Jump, 6));
                rig.Frame();
                rig.Frame();
                T.Equal(1, rig.Lane(5, MiniSv.CanXyz), "the power is on, one frame after the jump");
                T.Equal(0, rig.Lane(6, MiniSv.CanXyz), "not for the unit that was not sliding");
                T.Equal(1L, rig.Bond.Stats.Fires, "one fire");

                T.Equal(Verdict.Accepted, rig.Bond.Close(slide.FirstGrant, Rig.Script, rig.World.Frame).Verdict, "unit 5 stops sliding");
                rig.Frame();
                rig.InputEdges.Add(new Edge(EdgeKind.Input, Jump, 5));
                rig.Frames(2);
                T.Equal(1, rig.Lane(5, MiniSv.CanXyz), "a jump after the slide adds nothing");
                rig.Frames(8);
                T.Equal(1, rig.Lane(5, MiniSv.CanXyz), "frame 12 of the power");
                rig.Frame();
                T.Equal(0, rig.Lane(5, MiniSv.CanXyz), "and it ends after its 12 frames");
            }
        }

        public static void A_stat_change_on_a_whole_chunk()
        {
            T.Begin("masked stat grant");
            BondConfig config = BondConfig.Default;
            config.Masks = 2;
            config.ChunkCount = 4;
            config.KeepBack = 8;
            using (Rig rig = new Rig(256, config))
            {
                rig.Frame();
                MaskStore masks = rig.Bond.Masks;
                ushort set = masks.Acquire();
                ChunkMask.SetChunks(masks.Words(set), 1, 1);
                BondContext ctx = rig.Ctx();
                ctx.SetMask = set;
                AdmitResult r = rig.Say(Rig.Script, Rig.Cmd(Rig.VSpeed, Who.Set, 2000, frames: 3), ctx);
                T.Equal(Verdict.Accepted, r.Verdict, "accepted");
                T.Equal(64, r.Targets, "64 units");
                T.Equal(1, r.Grants, "one grant");
                T.Equal(2, r.Ops, "two ops in the journal: open the grant, add the stat");
                masks.Release(set);
                rig.Frame();
                T.Equal(600, rig.Speed(64), "first unit of the chunk");
                T.Equal(600, rig.Speed(127), "last unit of the chunk");
                T.Equal(500, rig.Speed(63), "the unit before the chunk");
                T.Equal(500, rig.Speed(128), "the unit after the chunk");
                T.Equal(64, rig.World.ActiveStatOps, "64 stat ops in the world, all with the grant's source id");
                rig.Frames(3);
                T.Equal(500, rig.Speed(64), "taken back from the whole chunk by one masked op");
                T.Equal(0, rig.World.ActiveStatOps, "no stat op left");
                rig.Frames(config.KeepBack + 2);
                T.Equal(0, masks.LiveMasks, "the mask is freed when nothing can need it");
            }
        }

        public static void The_low_health_rule_as_a_reactor()
        {
            T.Begin("the low-health rule");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                const ushort HitSymbol = 0;
                const ushort Weapon = MiniSv.Rage;

                ReactorDef rule = default;
                rule.Edge = EdgeKind.Input; rule.EdgeId = HitSymbol;
                rule.Class = ClassKind.Holds; rule.ClassArg = Weapon;
                rule.CondCount = 1; rule.C0 = Cond.Ratio(MiniSv.Health, Cmp.Lt, 20, 100, MiniSv.MaxHealth);
                rule.EffectCount = 1; rule.E0 = new Effect(Rig.VXyz, frames: 30);
                Arm(rig, ref rule);

                rig.SayTo(Rig.Designer, Rig.VRage, 10);
                rig.SayTo(Rig.Designer, Rig.VRage, 11);
                rig.Frame();

                Action<uint, int> hit = (unit, amount) =>
                {
                    rig.SayTo(Rig.Script, Rig.VHit, unit, amount: amount);
                    rig.InputEdges.Add(new Edge(EdgeKind.Input, HitSymbol, unit));
                };
                hit(10, 85);
                hit(11, 75);
                hit(12, 85);
                rig.Frame();
                T.Equal(15, rig.Health(10), "unit 10 at 15");
                T.Equal(0, rig.Lane(10, MiniSv.CanXyz), "a reaction lands on the next frame, like an sv edge rule");
                rig.Frame();
                T.Equal(1, rig.Lane(10, MiniSv.CanXyz), "unit 10 can do XYZ");
                T.Equal(0, rig.Lane(11, MiniSv.CanXyz), "unit 11: health is not below 20%");
                T.Equal(0, rig.Lane(12, MiniSv.CanXyz), "unit 12: no weapon");
                T.Equal(1L, rig.Bond.Stats.Fires, "exactly one fire");

                hit(11, 10);
                rig.Frames(2);
                T.Equal(1, rig.Lane(11, MiniSv.CanXyz), "unit 11 qualifies on its next hit");

                rig.Frames(27);
                T.Equal(1, rig.Lane(10, MiniSv.CanXyz), "frame 30 of the unlock");
                rig.Frame();
                T.Equal(0, rig.Lane(10, MiniSv.CanXyz), "the unlock ended by itself");
                T.Equal(1, rig.Lane(11, MiniSv.CanXyz), "the later one is still on");

                ReactorDef drops = Reactor(EdgeKind.EventEnter, MiniSv.EvLowHealth, new Effect(Rig.VVulnerable, frames: 4));
                Arm(rig, ref drops);
                rig.Frame();
                rig.SayTo(Rig.Script, Rig.VHit, 50, amount: 71);
                rig.Frames(2);
                T.Equal(1, rig.Lane(50, MiniSv.Vulnerable), "the edge reading fired");
                rig.SayTo(Rig.Script, Rig.VHit, 50, amount: 5);
                rig.Frames(2);
                T.Equal(1, rig.Lane(50, MiniSv.Vulnerable), "no second fire while it stays low");
            }
        }

        public static void Admission_is_default_deny()
        {
            T.Begin("admission");
            BondConfig config = BondConfig.Default;
            using (Rig rig = new Rig(128, config))
            {
                rig.Frame();
                BondContext ctx = rig.Ctx(speaker: 1, target: 2);

                T.Equal(Reason.UnknownVerb, rig.Say(Rig.Dev, Rig.Cmd(999, Who.MyTarget), ctx).Reason, "unknown verb");
                T.Equal(Reason.UnknownIssuer, rig.Say(BondIds.ReactorIssuer, Rig.Cmd(Rig.VHeal, Who.MyTarget, 5), ctx).Reason, "the reactor issuer is not for commands");
                T.Equal(Reason.UnknownIssuer, rig.Say(999, Rig.Cmd(Rig.VHeal, Who.MyTarget, 5), ctx).Reason, "issuer out of range");
                T.Equal(Reason.IssuerNotAllowed, rig.Say(Rig.Player, Rig.Cmd(Rig.VHit, Who.MyTarget, 5), ctx).Reason, "a player may not use a dev verb");
                T.Equal(Reason.IssuerNotAllowed, rig.Say(77, Rig.Cmd(Rig.VHeal, Who.MyTarget, 5), ctx).Reason, "an issuer with no class may do nothing");
                T.Equal(Reason.WhoNotAllowed, rig.Say(Rig.Dev, Rig.Cmd(Rig.VUndo, Who.MyTarget), ctx).Reason, "who not allowed for this verb");
                BondCommand badWho = Rig.Cmd(Rig.VHeal, Who.MyTarget, 5); badWho.Who = (Who)200;
                T.Equal(Reason.WhoNotAllowed, rig.Say(Rig.Dev, badWho, ctx).Reason, "who out of range");
                T.Equal(Reason.NoTarget, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Aimed, 5), ctx).Reason, "nothing aimed at");

                T.Equal(Reason.AmountOutOfRange, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.MyTarget, 501), ctx).Reason, "above the limit: rejected");
                T.Equal(Reason.AmountOutOfRange, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.MyTarget, -3), ctx).Reason, "below the limit: rejected");
                T.Equal(Reason.AmountOutOfRange, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.MyTarget), ctx).Reason, "missing amount, default 0 is outside 1..500");
                T.Equal(Reason.AmountOutOfRange, rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.MyTarget, 5001), ctx).Reason, "stat limit");
                T.Equal(Reason.ZeroAmount, rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.MyTarget), ctx).Reason, "a zero stat change is refused");
                T.Equal(Reason.BadShape, rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.MyTarget, 100, arg0: MiniSv.Cap), ctx).Reason, "shape not allowed");
                T.Equal(Reason.DurationOutOfRange, rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.MyTarget, 100, frames: 601), ctx).Reason, "too long");
                T.Equal(Reason.DurationOutOfRange, rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.MyTarget, 100, frames: -1), ctx).Reason, "negative duration");
                T.Equal(Reason.DurationNotAllowed, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.MyTarget, 5, frames: 10), ctx).Reason, "an instant verb takes no duration");
                T.Equal(Reason.BadArgument, rig.Say(Rig.Dev, Rig.Cmd(Rig.VArm, Who.None, arg0: 55), rig.Ctx()).Reason, "no such reactor definition");
                T.Equal(0, rig.Bond.Input.Used, "nothing was journaled by any of these");

                rig.SayTo(Rig.Dev, Rig.VHit, 2, amount: 60);
                rig.Frame();
                T.Equal(40, rig.Health(2), "hit for 60");
                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Dev, Rig.VHeal, 2, amount: 9999).Verdict, "heal is clamped to its limit");
                rig.Frame();
                T.Equal(100, rig.Health(2), "healed by the clamped 500, capped at MaxHealth by the world");

                BondContext many = rig.Ctx();
                many.SelectionCount = 16;
                for (int i = 0; i < 16; i++) many.Selection[i] = (uint)(60 + i);
                T.Equal(Verdict.Accepted, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Selection, 5), many).Verdict, "16 targets fit");
                rig.Verb(Rig.VHeal)->MaxTargets = 15;
                T.Equal(Reason.TooManyTargets, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Selection, 5), many).Reason, "16 targets are too many for a limit of 15");
                many.SelectionCount = 3; many.Selection[1] = many.Selection[0];
                T.Equal(2, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Selection, 5), many).Targets, "duplicates in a selection count once");
                many.SelectionCount = 9999;
                T.Equal(Reason.TooManyTargets, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Selection, 5), many).Reason, "a corrupt selection count is refused");

                BondContext old = rig.Ctx(target: 3);
                rig.Frames(121);
                T.Equal(Reason.Stale, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.MyTarget, 5), old).Reason, "121 frames old, limit 120");

                ulong lyra = Hash64.Name(System.Text.Encoding.UTF8.GetBytes("Lyra"));
                T.Equal(Reason.NoTarget, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Named, 5, name: lyra), rig.Ctx()).Reason, "unknown name");
                rig.Bond.Names.Add(lyra, 64);
                AdmitResult named = rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Named, 5, name: Hash64.Name(System.Text.Encoding.UTF8.GetBytes(" lyra "))), rig.Ctx());
                T.Equal(Verdict.Accepted, named.Verdict, "name found, however it is spaced or cased");
                T.Equal(64u, named.Target0, "Lyra is slot 64");
                rig.Bond.Names.Add(lyra, 65);
                T.Equal(Reason.AmbiguousTarget, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.Named, 5, name: lyra), rig.Ctx()).Reason, "two Lyras: ask, never guess");

                int used = rig.Bond.Input.Used;
                AdmitResult q = rig.Say(Rig.Player, Rig.Cmd(Rig.VQuery, Who.MyTarget), rig.Ctx(target: 9), confidenceBp: 100);
                T.Equal(Verdict.Accepted, q.Verdict, "question accepted at low confidence");
                T.Equal(9u, q.Target0, "question target");
                T.Equal(used, rig.Bond.Input.Used, "a question journals nothing");
            }
        }

        public static void Confidence_confirm_modes_and_rate()
        {
            T.Begin("confidence, confirm, modes, rate");
            BondConfig config = BondConfig.Default;
            config.ConfirmFrames = 20;
            using (Rig rig = new Rig(128, config))
            {
                rig.Frame();
                T.Equal(Reason.LowConfidence, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.MyTarget, 10), rig.Ctx(target: 1), 2999).Reason, "too unsure: refused");
                T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.MyTarget, 10), rig.Ctx(target: 1), 3000).Verdict, "unsure: ask");
                T.Equal(Verdict.Accepted, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.MyTarget, 10), rig.Ctx(target: 2), 6000).Verdict, "sure enough: do it");
                T.Check(!rig.Bond.HasPending(Rig.Dev, rig.World.Frame), "a new sentence replaced the pending one");
                rig.Frame();
                T.Equal(100, rig.Health(1), "the unconfirmed hit never happened");
                T.Equal(90, rig.Health(2), "the accepted hit happened");

                AdmitResult nuke = rig.Say(Rig.Dev, Rig.Cmd(Rig.VNuke, Who.MyTarget, 5000), rig.Ctx(target: 3), 10000);
                T.Equal(Verdict.NeedsConfirm, nuke.Verdict, "high risk asks");
                rig.Frames(3);
                T.Equal(100, rig.Health(3), "nothing yet");
                T.Check(rig.Bond.HasPending(Rig.Dev, rig.World.Frame), "pending");
                T.Equal(Reason.NothingToConfirm, rig.Bond.Confirm(Rig.Player, rig.World.Frame).Reason, "someone else cannot confirm it");
                AdmitResult done = rig.Bond.Confirm(Rig.Dev, rig.World.Frame);
                T.Equal(Verdict.Accepted, done.Verdict, "confirmed");
                T.Equal(nuke.Seq, done.Seq, "the same command");
                rig.Frame();
                T.Equal(0, rig.Health(3), "applied after confirm");
                T.Equal(Reason.NothingToConfirm, rig.Bond.Confirm(Rig.Dev, rig.World.Frame).Reason, "only once");

                rig.Say(Rig.Dev, Rig.Cmd(Rig.VNuke, Who.MyTarget, 5000), rig.Ctx(target: 4), 10000);
                rig.Frames(21);
                T.Equal(Reason.NothingToConfirm, rig.Bond.Confirm(Rig.Dev, rig.World.Frame).Reason, "a confirm does not wait forever");
                T.Equal(100, rig.Health(4), "expired without effect");

                T.Equal(Verdict.Accepted, rig.Say(Rig.Script, Rig.Cmd(Rig.VNuke, Who.MyTarget, 5000), rig.Ctx(target: 5), 0).Verdict, "trusted");

                rig.Bond.Mode = Mode.Off;
                T.Equal(Reason.Disabled, rig.Say(Rig.Script, Rig.Cmd(Rig.VHeal, Who.MyTarget, 5), rig.Ctx(target: 6)).Reason, "off");
                rig.Bond.Mode = Mode.Shadow;
                int used = rig.Bond.Input.Used;
                AdmitResult shadow = rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.MyTarget, 2000), rig.Ctx(target: 6));
                T.Equal(Verdict.Shadowed, shadow.Verdict, "shadow: checked and lowered");
                T.Equal(2, shadow.Ops, "shadow reports what would happen");
                T.Equal(used, rig.Bond.Input.Used, "shadow applies nothing");
                rig.Bond.Mode = Mode.Suggest;
                T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.MyTarget, 5), rig.Ctx(target: 6)).Verdict, "suggest: everything asks");
                T.Equal(Verdict.Accepted, rig.Say(Rig.Dev, Rig.Cmd(Rig.VQuery, Who.MyTarget), rig.Ctx(target: 6)).Verdict, "but a question never needs a confirm");
                rig.Bond.Mode = Mode.Auto;
            }

            config = BondConfig.Default;
            config.RateBurst = 2;
            config.RatePer1024Frames = 512;
            using (Rig rig = new Rig(128, config))
            {
                rig.Frame();
                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player, Rig.VHeal, 1, 5).Verdict, "1 of 2");
                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player, Rig.VHeal, 1, 5).Verdict, "2 of 2");
                T.Equal(Reason.RateLimited, rig.SayTo(Rig.Player, Rig.VHeal, 1, 5).Reason, "the third at once is too fast");
                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player2, Rig.VHeal, 1, 5).Verdict, "another issuer has its own budget");
                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Script, Rig.VHeal, 1, 5).Verdict, "trusted issuers are not limited");
                rig.Frame();
                T.Equal(Reason.RateLimited, rig.SayTo(Rig.Player, Rig.VHeal, 1, 5).Reason, "one frame is not enough");
                rig.Frame();
                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player, Rig.VHeal, 1, 5).Verdict, "earned back after two frames");
            }
        }

        public static void Masks_reach_many_units_with_one_op()
        {
            T.Begin("masked commands");
            BondConfig config = BondConfig.Default;
            const int entities = 4096;
            config.Masks = 4;
            config.ChunkCount = entities / 64;
            config.MaxOpsPerFrame = 2000;
            config.KeepBack = 8;
            using (Rig rig = new Rig(entities, config))
            {
                rig.Frame();
                MaskStore masks = rig.Bond.Masks;
                ushort set = masks.Acquire();
                int members = 0;
                for (uint s = 0; s < entities; s += 3) { ChunkMask.Set(masks.Words(set), s); members++; }
                BondContext ctx = rig.Ctx(speaker: 1);
                ctx.SetMask = set;

                int usedBefore = rig.Bond.Input.Used;
                AdmitResult r = rig.Say(Rig.Script, Rig.Cmd(Rig.VHit, Who.Set, 10), ctx);
                T.Equal(Verdict.Accepted, r.Verdict, "accepted");
                T.Equal(members, r.Targets, "target count is the size of the set");
                T.Equal(usedBefore + 1, rig.Bond.Input.Used, "ONE op in the journal for " + members + " units");
                T.Equal(members, rig.Bond.Input.WeightAt(r.Frame), "but it counts its targets against the frame budget");
                T.Equal(2, masks.RefCount(set), "the journal holds the mask");

                AdmitResult second = rig.Say(Rig.Script, Rig.Cmd(Rig.VHit, Who.Set, 10), ctx);
                T.Equal(Verdict.Accepted, second.Verdict, "a second one is accepted");
                T.Equal(r.Frame + 1, second.Frame, "for the next frame");

                SvSink sink = new SvSink(rig.World);
                rig.Bond.Apply(rig.World.Frame, ref sink);
                T.Equal((long)members, sink.MaskedTargets, "the sink saw every member");
                T.Check(sink.MaskedInOrder, "in ascending slot order (chunk order: sv's fastest load shape)");
                rig.World.Step();
                T.Equal(90, rig.Health(0), "member hit");
                T.Equal(100, rig.Health(1), "non-member untouched");
                T.Equal(90, rig.Health(4095), "last member hit");
                rig.Frame();
                T.Equal(80, rig.Health(0), "the moved command landed one frame later");

                AdmitResult grant = rig.Say(Rig.Script, Rig.Cmd(Rig.VInvisible, Who.Set, frames: 3), ctx);
                T.Equal(Verdict.Accepted, grant.Verdict, "masked grant accepted");
                T.Equal(1, grant.Grants, "one grant for the whole set");
                masks.Release(set);
                T.Check(masks.IsLive(set), "still alive");
                uint g = grant.Frame;
                while (rig.World.Frame <= g) rig.Frame();
                T.Equal(1, rig.Lane(3, MiniSv.Invisible), "member invisible");
                T.Check(rig.Rewind(g), "rewind to the frame of the masked grant");
                T.Equal(0, rig.Bond.Ledger.LiveCount, "the grant is gone again");
                rig.Frame();
                T.Equal(1, rig.Lane(3, MiniSv.Invisible), "and comes back when the frame runs again");
                T.Equal(0, rig.Lane(4, MiniSv.Invisible), "non-member not");
                rig.Frames(3);
                T.Equal(0, rig.Lane(3, MiniSv.Invisible), "the whole set came back after 3 frames");
                T.Equal(0, rig.Bond.Ledger.LiveCount, "grant closed");
                T.Check(masks.IsLive(set), "the mask stays while a rewind could still need it");
                rig.Frames(config.KeepBack + 2);
                T.Check(!masks.IsLive(set), "and is freed once nothing can");
                T.Equal(0, masks.LiveMasks, "mask pool is empty again");
            }
        }

        public static void A_reaction_chain_is_cut_at_the_depth_cap()
        {
            T.Begin("depth cap");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                ReactorDef ping = Reactor(EdgeKind.EventEnter, MiniSv.EvInvisible, new Effect(Rig.VRevokeInvisible));
                ReactorDef pong = Reactor(EdgeKind.EventLeave, MiniSv.EvInvisible, new Effect(Rig.VInvisible));
                Arm(rig, ref ping);
                Arm(rig, ref pong);
                rig.Frame();
                rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 3));
                rig.Frames(4);
                T.Equal(3L, rig.Bond.Stats.Fires, "ping (depth 1), pong (depth 2), ping (depth 3)");
                T.Equal(1L, rig.Bond.Stats.Suppressed, "the fourth hop is cut");
                rig.Frames(40);
                T.Equal(3L, rig.Bond.Stats.Fires, "and the chain stays dead");
                T.Equal(0, rig.Lane(3, MiniSv.Invisible), "it ended revoked");
                T.Equal(0, rig.Lane(4, MiniSv.Invisible), "other units were never involved");

                rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 9));
                rig.Frames(10);
                T.Equal(6L, rig.Bond.Stats.Fires, "a second unit gets its own three hops");
                T.Equal(2L, rig.Bond.Stats.Suppressed, "and its own cut");
            }
        }

        public static void A_repeated_condition_is_one_condition()
        {
            T.Begin("a repeated != is one condition");
            ReactorDef once = Reactor(EdgeKind.Input, 2, new Effect(Rig.VHeal, amount: 1));
            once.CondCount = 1; once.C0 = Cond.Value(0, Cmp.Ne, 5);
            ReactorDef twice = once;
            twice.CondCount = 2; twice.C1 = Cond.Value(0, Cmp.Ne, 5);
            T.Equal(RuleReason.None, RuleForm.Canonical(ref once), "x != 5");
            T.Equal(RuleReason.None, RuleForm.Canonical(ref twice), "x != 5 AND x != 5");
            T.Equal(RuleForm.Hash(ref once), RuleForm.Hash(ref twice), "the same rule, the same hash");
        }

        public static void Revoke_all_names_another_issuer_only_when_trusted()
        {
            T.Begin("revoke all names another issuer only when trusted");
            using (Rig rig = new Rig(64, BondConfig.Default))
            {
                rig.Frame();
                T.Equal(Reason.BadArgument, rig.Say(Rig.Dev, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Designer), rig.Ctx()).Reason, "an untrusted issuer cannot name another issuer");
                T.Equal(Reason.BadArgument, rig.Say(Rig.Dev, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: 255), rig.Ctx()).Reason, "or every reactor");
                T.Check(rig.Say(Rig.Dev, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Dev), rig.Ctx()).Reason != Reason.BadArgument, "it can name itself");
                T.Check(rig.Say(Rig.Designer, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Dev), rig.Ctx()).Reason != Reason.BadArgument, "a trusted issuer can name another");
            }
        }

        public static void Undo_takes_back_the_clause_said_last()
        {
            T.Begin("undo takes back the clause said last");
            RuleDraft d = default;
            d.When(EdgeKind.Input, 1);
            d.Then(Rig.VHeal, 5);
            d.For(ClassKind.Template, 1);
            d.HoldAs(Hold.Once);
            d.For(ClassKind.Template, 2);
            T.Equal(RuleReason.None, d.UndoLast(), "undo");
            T.Equal(ClassKind.Any, d.Def.Class, "the For said last is taken back");
            T.Equal(Hold.Once, d.Hold, "the hold stays");
            T.Equal(RuleReason.None, d.UndoLast(), "undo again");
            T.Equal(Hold.Unset, d.Hold, "then the hold");
            T.Equal(1, (int)d.Def.EffectCount, "the effect stays");
        }

        public static void A_frame_past_the_window_is_a_bad_argument_not_a_full_journal()
        {
            T.Begin("a frame past the window is a bad argument");
            using (Rig rig = new Rig(64, BondConfig.Default))
            {
                rig.Frame();
                BondCommand heal = Rig.Cmd(Rig.VHeal, Who.MyTarget, amount: 5);
                BondContext ctx = rig.Ctx(speaker: 1, target: 2);
                AdmitResult far = rig.Bond.Admit(ref heal, ref ctx, Rig.Dev, 10000, rig.Bond.NextFrame + 100000);
                T.Equal(Reason.BadArgument, far.Reason, "a frame far past the window");
                AdmitResult now = rig.Say(Rig.Dev, Rig.Cmd(Rig.VHeal, Who.MyTarget, amount: 5), rig.Ctx(speaker: 1, target: 2));
                T.Equal(Verdict.Accepted, now.Verdict, "the same command now is fine");
            }
        }

        public static void A_rule_effect_takes_the_verbs_default_shape()
        {
            T.Begin("a rule effect takes the verb's default shape");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.Frame();
                ReactorDef boost = Reactor(EdgeKind.Input, 5, new Effect(Rig.VSpeed, amount: 10, frames: 30));
                Arm(rig, ref boost, issuer: Rig.Dev);
                rig.Frame();
                rig.InputEdges.Add(new Edge(EdgeKind.Input, 5, 4));
                rig.Frames(2);
                int shape = -1, adds = 0;
                Journal derived = rig.Bond.Derived;
                for (uint f = derived.BaseFrame; derived.InWindow(f); f++)
                    for (int node = derived.First(f); node >= 0; node = derived.Next(node))
                        if (derived.Op(node)->Kind == OpKind.StatAdd) { shape = derived.Op(node)->B & 0xFF; adds++; }
                T.Equal(1, adds, "the press fired the boost");
                T.Equal((int)MiniSv.Additive, shape, "with the verb's default shape, as the same command said aloud");

                BondTables tables = rig.Tables;
                Effect capped = new Effect(Rig.VSpeed, amount: 10, frames: 30, arg0: MiniSv.Cap);
                T.Equal(Reason.BadShape, BondLoop.CheckEffect(ref tables, ref capped), "a shape the verb does not allow is refused when the rule is built");
                Effect multi = new Effect(Rig.VSpeed, amount: 10, frames: 30, arg0: MiniSv.Multi);
                T.Equal(Reason.None, BondLoop.CheckEffect(ref tables, ref multi), "an allowed shape is kept");
            }
        }

        public static void A_pending_confirm_keeps_the_units_it_read_back()
        {
            T.Begin("a pending confirm keeps its units");
            BondConfig config = BondConfig.Default;
            config.Masks = 2;
            config.ChunkCount = 4;
            config.KeepBack = 8;
            config.ConfirmFrames = 20;
            using (Rig rig = new Rig(256, config))
            {
                rig.Frame();
                MaskStore masks = rig.Bond.Masks;
                ushort chunkOne = masks.Acquire();
                ChunkMask.SetChunks(masks.Words(chunkOne), 1, 1);
                BondContext ctx = rig.Ctx();
                ctx.SetMask = chunkOne;
                AdmitResult asked = rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.Set, 10), ctx, 3000);
                T.Equal(Verdict.NeedsConfirm, asked.Verdict, "unsure: ask");
                masks.Release(chunkOne);
                T.Check(masks.IsLive(chunkOne), "the waiting confirm holds the unit set");
                ushort chunkTwo = masks.Acquire();
                T.Check(chunkTwo != chunkOne, "a new set cannot take the id of the one waiting");
                ChunkMask.SetChunks(masks.Words(chunkTwo), 2, 1);
                T.Equal(Verdict.Accepted, rig.Bond.Confirm(Rig.Dev, rig.World.Frame).Verdict, "confirmed");
                masks.Release(chunkTwo);
                rig.Frame();
                T.Equal(90, rig.Health(64), "the unit read back was hit");
                T.Equal(100, rig.Health(128), "a unit of the later set was not");
                rig.Frames(config.KeepBack + 2);
                T.Equal(0, masks.LiveMasks, "every set is freed when nothing can need it");

                ushort waiting = masks.Acquire();
                ChunkMask.SetChunks(masks.Words(waiting), 1, 1);
                ctx = rig.Ctx();
                ctx.SetMask = waiting;
                T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.Set, 10), ctx, 3000).Verdict, "ask again");
                masks.Release(waiting);
                rig.Bond.CancelPending(Rig.Dev);
                T.Equal(0, masks.LiveMasks, "a cancelled confirm lets its set go");
            }
        }

        public static void Depth_marks_reach_the_oldest_frame_a_rewind_accepts()
        {
            T.Begin("depth marks reach the oldest rewind frame");
            BondConfig config = BondConfig.Default;
            using (Rig rig = new Rig(64, config))
            {
                rig.Frames(config.KeepBack + 40);
                BondLoop bond = rig.Bond;
                T.Check(bond.Derived.BaseFrame + config.DepthFrames - 1 <= bond.Input.BaseFrame, "the derived journal keeps DepthFrames - 1 frames more than the input journal");
                T.Check(bond.Rewind(bond.Input.BaseFrame), "a rewind to the oldest input frame is accepted");
            }
        }


        public static void Depth_marks_follow_a_changed_history()
        {
            T.Begin("depth marks after a changed history");
            ulong straight = 0, rewound = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                using (Rig rig = new Rig(128, BondConfig.Default))
                {
                    ReactorDef ping = Reactor(EdgeKind.EventEnter, MiniSv.EvInvisible, new Effect(Rig.VRevokeInvisible));
                    ReactorDef pong = Reactor(EdgeKind.EventLeave, MiniSv.EvInvisible, new Effect(Rig.VInvisible));
                    ReactorDef press = Reactor(EdgeKind.Input, 5, new Effect(Rig.VXyz, frames: 50));
                    Arm(rig, ref ping);
                    Arm(rig, ref pong);
                    Arm(rig, ref press);
                    rig.Frames(2);
                    uint a = rig.World.Frame;

                    AdmitResult x = default;
                    if (pass == 1) x = rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 3));
                    rig.Say(Rig.Player2, Rig.Cmd(Rig.VInvisible, Who.Me), rig.Ctx(speaker: 9));
                    if (pass == 1)
                    {
                        rig.Frames(5);
                        T.Equal(2L, rig.Bond.Stats.Suppressed, "both chains were cut");
                        T.Check(rig.Bond.CancelCommand(x.Frame, Rig.Player, x.Seq), "the command on unit 3 is taken back");
                        T.Check(rig.Rewind(a), "and the frames run again without it");
                    }
                    rig.Frame();
                    rig.InputEdges.Add(new Edge(EdgeKind.Input, 5, 3));
                    rig.Frame();
                    rig.Frames(8);
                    T.Equal(1, rig.Lane(3, MiniSv.CanXyz), "the press fired");
                    T.Equal(0, rig.Lane(3, MiniSv.Invisible), "unit 3 was never invisible in this history");
                    if (pass == 0) straight = rig.Digest(); else rewound = rig.Digest();
                }
            }
            T.Equal(straight, rewound, "same state, same depths, as the run where the command never existed");
        }

        struct ListLog : IOpVisitor
        {
            public List<BondOp> Ops;
            public void Visit(ref BondOp op) { Ops.Add(op); }
        }

        public static void The_log_sees_every_command_op_once()
        {
            T.Begin("replay log");
            BondConfig config = BondConfig.Default;
            config.KeepBack = 8;
            using (Rig rig = new Rig(128, config))
            {
                ListLog log; log.Ops = new List<BondOp>();
                long admitted = 0;
                Rng rng = new Rng(3);
                for (int f = 0; f < 80; f++)
                {
                    for (int i = rng.Below(4); i > 0; i--)
                    {
                        ushort issuer = rng.Chance(50) ? Rig.Dev : Rig.Script;
                        AdmitResult r = rng.Chance(50) ? rig.SayTo(issuer, Rig.VHit, (uint)rng.Below(128), rng.Range(1, 9))
                                                       : rig.SayTo(issuer, Rig.VSpeed, (uint)rng.Below(128), rng.Range(1, 900), rng.Range(1, 20));
                        if (r.Verdict == Verdict.Accepted) admitted += r.Ops;
                    }
                    SvSink sink = new SvSink(rig.World);
                    T.Equal(FrameResult.Ok, rig.Bond.Apply(rig.World.Frame, ref sink, ref log), "apply with a log");
                    rig.World.Step();
                }
                long inWindow = 0;
                for (uint f = rig.Bond.Input.BaseFrame; f < rig.World.Frame + 4; f++) inWindow += rig.Bond.Input.CountAt(f);
                T.Equal(admitted, log.Ops.Count + inWindow, "logged + still rewindable = everything admitted");
                T.Check(log.Ops.Count > 100, "the log is not empty (" + log.Ops.Count + ")");
                bool ordered = true, old = true;
                for (int i = 0; i < log.Ops.Count; i++)
                {
                    if (i > 0)
                    {
                        BondOp x = log.Ops[i - 1], y = log.Ops[i];
                        ordered &= x.Frame < y.Frame || (x.Frame == y.Frame && x.Key < y.Key);
                    }
                    old &= log.Ops[i].Frame < rig.Bond.Input.BaseFrame;
                }
                T.Check(ordered, "strictly in canonical order: frame, then (issuer, seq, sub)");
                T.Check(old, "only ops that can no longer be rewound to are logged");
            }
        }

        public static void A_full_frame_moves_the_whole_command()
        {
            T.Begin("frame budget and atomic commands");
            BondConfig config = BondConfig.Default;
            config.MaxOpsPerFrame = 4;
            config.MaxDefer = 2;
            using (Rig rig = new Rig(128, config))
            {
                rig.Frame();
                uint now = rig.World.Frame;
                Func<uint, uint, AdmitResult> pair = (a, b) =>
                {
                    BondContext c = rig.Ctx();
                    c.SelectionCount = 2; c.Selection[0] = a; c.Selection[1] = b;
                    return rig.Say(Rig.Dev, Rig.Cmd(Rig.VSpeed, Who.Selection, 1000), c);
                };
                T.Equal(now, pair(10, 11).Frame, "first: this frame (2 of 4)");
                T.Equal(now, pair(12, 13).Frame, "second: this frame (4 of 4)");
                AdmitResult third = pair(14, 15);
                T.Equal(now + 1, third.Frame, "third: the whole command moves to the next frame");
                pair(16, 17);
                T.Equal(now + 2, pair(18, 19).Frame, "then the one after");
                pair(20, 21);
                T.Equal(Reason.FrameFull, pair(22, 23).Reason, "and when every allowed frame is full it is refused, whole");

                rig.Frame();
                T.Equal(550, rig.Speed(10), "frame 1 commands applied");
                T.Equal(550, rig.Speed(13), "frame 1 commands applied");
                T.Equal(500, rig.Speed(14), "the moved command: neither target yet");
                T.Equal(500, rig.Speed(15), "the moved command: neither target yet");
                rig.Frame();
                T.Equal(550, rig.Speed(14), "the moved command: both targets together");
                T.Equal(550, rig.Speed(15), "the moved command: both targets together");
                T.Equal(500, rig.Speed(22), "the refused command: nothing, ever");
            }
        }

        public static void A_grant_that_cannot_be_tracked_is_not_applied()
        {
            T.Begin("ledger full");
            BondConfig config = BondConfig.Default;
            config.Grants = 4;
            config.GrantReserve = 0;
            using (Rig rig = new Rig(128, config))
            {
                rig.Frame();
                for (uint i = 0; i < 4; i++) T.Equal(Verdict.Accepted, rig.SayTo(Rig.Dev, Rig.VSpeed, 10 + i, 1000).Verdict, "grant " + i);
                rig.Frame();
                T.Equal(4, rig.Bond.Ledger.LiveCount, "ledger is full");
                T.Equal(Reason.LedgerFull, rig.SayTo(Rig.Dev, Rig.VSpeed, 20, 1000).Reason, "admission refuses a grant it could not track");

                BondOp* ops = stackalloc BondOp[2];
                ops[0] = default; ops[1] = default;
                ops[0].Frame = ops[1].Frame = rig.World.Frame;
                ops[0].Issuer = ops[1].Issuer = Rig.Player2;
                ops[0].Seq = ops[1].Seq = 0;
                ops[0].Verb = ops[1].Verb = Rig.VSpeed;
                ops[0].Grant = ops[1].Grant = 0x04000001;
                ops[0].Target = ops[1].Target = 20;
                ops[0].Mask = ops[1].Mask = BondIds.NoMask;
                ops[0].Kind = OpKind.GrantOpen; ops[0].A = (ushort)GrantKind.Stat;
                ops[1].Kind = OpKind.StatAdd; ops[1].A = 1; ops[1].Amount = 1000; ops[1].B = MiniSv.Additive;
                T.Equal(JournalAdd.Ok, rig.Bond.AddRemote(ops, 2), "remote ops stored");
                rig.Frame();
                T.Equal(500, rig.Speed(20), "the effect was NOT applied: an effect nobody can take back never starts");
                T.Equal(1L, rig.Bond.Stats.GrantsDropped, "counted");
                T.Equal(550, rig.Speed(10), "the tracked grants are fine");
            }
        }

        public static void Host_ops_and_host_grants()
        {
            T.Begin("host ops");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.Frame();
                BondContext there = rig.Ctx(speaker: 1, target: 5);
                there.PlaceX = 12; there.PlaceY = 8;
                T.Equal(Verdict.Accepted, rig.Say(Rig.Player, Rig.Cmd(Rig.VMoveTo, Who.MyTarget), there).Verdict, "'go there' accepted");
                rig.Frame();
                T.Equal(12, rig.Lane(5, MiniSv.PosX), "the place went to the host op");
                T.Equal(8, rig.Lane(5, MiniSv.PosY), "the place went to the host op");

                for (int order = 0; order < 2; order++)
                {
                    BondContext a = rig.Ctx(target: 6); a.PlaceX = 100;
                    BondContext b = rig.Ctx(target: 6); b.PlaceX = 200;
                    if (order == 0) { rig.Say(Rig.Player, Rig.Cmd(Rig.VMoveTo, Who.MyTarget), a); rig.Say(Rig.Player2, Rig.Cmd(Rig.VMoveTo, Who.MyTarget), b); }
                    else { rig.Say(Rig.Player2, Rig.Cmd(Rig.VMoveTo, Who.MyTarget), b); rig.Say(Rig.Player, Rig.Cmd(Rig.VMoveTo, Who.MyTarget), a); }
                    rig.Frame();
                    T.Equal(200, rig.Lane(6, MiniSv.PosX), "the higher issuer is applied last, in both arrival orders");
                }

                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player, Rig.VAura, 7, amount: 5, frames: 3).Verdict, "host grant accepted");
                rig.Frame();
                T.Equal(5, rig.Lane(7, MiniSv.Aura), "host op applied");
                rig.Frames(3);
                T.Equal(0, rig.Lane(7, MiniSv.Aura), "host undo op applied at the end");
            }
        }

        public static void Omitted_host_arg1_does_not_reuse_a_previous_value()
        {
            T.Begin("optional host Arg1");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.Frame();
                int neighborX = rig.Lane(9, MiniSv.PosX);
                int neighborY = rig.Lane(9, MiniSv.PosY);
                BondCommand cmd = Rig.Cmd(Rig.VMoveTo, Who.MyTarget, amount: 12);
                cmd.Arg1 = unchecked((uint)-17);
                cmd.Presence |= Has.Arg1;
                BondContext ctx = rig.Ctx(target: 5);
                ctx.NoPlace = 1;
                T.Equal(Verdict.Accepted, rig.Say(Rig.Player, cmd, ctx).Verdict, "explicit Arg1");
                rig.Frame();
                T.Equal(12, rig.Lane(5, MiniSv.PosX), "explicit X");
                T.Equal(-17, rig.Lane(5, MiniSv.PosY), "explicit signed Y");

                cmd.Presence &= ~Has.Arg1;
                ctx = rig.Ctx(target: 6);
                ctx.NoPlace = 1;
                T.Equal(Verdict.Accepted, rig.Say(Rig.Player, cmd, ctx).Verdict, "omitted Arg1 with stale storage");
                rig.Frame();
                T.Equal(12, rig.Lane(6, MiniSv.PosX), "omission preserves X");
                T.Equal(0, rig.Lane(6, MiniSv.PosY), "omission does not carry stale Y");

                cmd.Arg1 = 8;
                cmd.Presence |= Has.Arg1;
                ctx = rig.Ctx(target: 7);
                ctx.NoPlace = 1;
                T.Equal(Verdict.Accepted, rig.Say(Rig.Player, cmd, ctx).Verdict, "Arg1 explicitly restored");
                rig.Frame();
                T.Equal(12, rig.Lane(7, MiniSv.PosX), "restored X");
                T.Equal(8, rig.Lane(7, MiniSv.PosY), "restored Y");

                ctx = rig.Ctx(target: 8);
                ctx.PlaceX = 23;
                ctx.PlaceY = 31;
                T.Equal(Verdict.Accepted, rig.Say(Rig.Player, cmd, ctx).Verdict, "placed context overrides arguments");
                rig.Frame();
                T.Equal(23, rig.Lane(8, MiniSv.PosX), "placed X");
                T.Equal(31, rig.Lane(8, MiniSv.PosY), "placed Y");
                T.Equal(-17, rig.Lane(5, MiniSv.PosY), "previous target unchanged");
                T.Equal(neighborX, rig.Lane(9, MiniSv.PosX), "unaddressed neighbor X");
                T.Equal(neighborY, rig.Lane(9, MiniSv.PosY), "unaddressed neighbor Y");
            }
        }

        public static void A_verb_that_ends_itself_leaves_no_grant()
        {
            T.Begin("a verb that ends itself");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.Verb(Rig.VAura)->Flags |= VerbFlags.EndsItself;
                rig.Verb(Rig.VAura)->DefaultAmount = 1;
                BondTables tables = rig.Tables;

                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player, Rig.VAura, 7, amount: 5).Verdict, "said without a length");
                rig.Frame();
                T.Equal(5, rig.Lane(7, MiniSv.Aura), "the host op is applied");
                T.Equal(0, rig.Bond.Ledger.LiveCount, "no grant is left");
                rig.Frames(400);
                T.Equal(5, rig.Lane(7, MiniSv.Aura), "and nothing takes it back");

                T.Equal(Verdict.Accepted, rig.SayTo(Rig.Player, Rig.VAura, 8, amount: 4, frames: 3).Verdict, "said with a length");
                rig.Frame();
                T.Equal(1, rig.Bond.Ledger.LiveCount, "a length makes a grant");
                rig.Frames(3);
                T.Equal(0, rig.Lane(8, MiniSv.Aura), "which ends on time");

                ReactorDef free = Reactor(EdgeKind.EventEnter, MiniSv.EvInvisible, new Effect(Rig.VAura, amount: 3));
                uint freeArm = Arm(rig, ref free);
                rig.SayTo(Rig.Script, Rig.VInvisible, 9, frames: 5);
                rig.Frames(3);
                T.Equal(3, rig.Lane(9, MiniSv.Aura), "a rule starts it");
                rig.Frames(10);
                T.Equal(3, rig.Lane(9, MiniSv.Aura), "and the rule's event ending does not stop it");
                rig.Say(Rig.Designer, Rig.Cmd(Rig.VRevokeAll, Who.None), rig.Ctx());
                rig.Frames(3);
                T.Equal(0, rig.Bond.Reactors.ArmedCount, "the rule is gone");

                ReactorDef held = Reactor(EdgeKind.EventEnter, MiniSv.EvInvisible, new Effect(Rig.VAura, amount: 6), flags: ReactorFlags.Held);
                Arm(rig, ref held);
                rig.SayTo(Rig.Script, Rig.VInvisible, 10, frames: 5);
                rig.Frames(3);
                T.Equal(6, rig.Lane(10, MiniSv.Aura), "a held rule starts it");
                rig.Frames(10);
                T.Equal(0, rig.Lane(10, MiniSv.Aura), "and ends it with its trigger");

                RuleDraft draft = default;
                draft.When(EdgeKind.Input, 0);
                draft.Then(Rig.VAura, 2);
                T.Equal(RuleOpen.None, draft.Open(ref tables) & RuleOpen.Hold, "a rule need not say how long");
                rig.Verb(Rig.VAura)->Flags &= ~VerbFlags.EndsItself;
                T.Equal(RuleOpen.Hold, draft.Open(ref tables) & RuleOpen.Hold, "other grants still ask");
            }
        }

        public static void Reactors_are_grants()
        {
            T.Begin("reactor lifecycle");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.SayTo(Rig.Script, Rig.VHit, 4, 50);
                rig.SayTo(Rig.Script, Rig.VHit, 5, 30);
                rig.Frame();
                ReactorDef heal = Reactor(EdgeKind.Input, 1, new Effect(Rig.VHeal, amount: 7));
                uint grant = Arm(rig, ref heal, frames: 5, issuer: Rig.Dev);
                T.Check(grant != 0, "arming returns a grant id");

                int[] pressAt = { 1, 3, 5, 6, 8 };
                for (int f = 1; f <= 10; f++)
                {
                    if (Array.IndexOf(pressAt, f) >= 0) rig.InputEdges.Add(new Edge(EdgeKind.Input, 1, 4));
                    rig.Frame();
                }
                T.Equal(50 + 3 * 7, rig.Health(4), "fired for the presses in frames 1, 3 and 5; not after it expired");
                T.Equal(0, rig.Bond.Reactors.ArmedCount, "disarmed by expiry");

                ReactorDef once = Reactor(EdgeKind.Input, 2, new Effect(Rig.VHeal, amount: 1), flags: ReactorFlags.Once);
                Arm(rig, ref once);
                rig.Frame();
                T.Equal(1, rig.Bond.Reactors.ArmedCount, "armed");
                int before = rig.Health(4);
                rig.InputEdges.Add(new Edge(EdgeKind.Input, 2, 4));
                rig.InputEdges.Add(new Edge(EdgeKind.Input, 2, 5));
                rig.Frame();
                for (int i = 0; i < 3; i++) { rig.InputEdges.Add(new Edge(EdgeKind.Input, 2, 4)); rig.Frame(); }
                rig.Frame();
                T.Equal(before + 1, rig.Health(4), "once means once: the first edge in canonical order, and no later one");
                T.Equal(70, rig.Health(5), "the second press of the same frame did not fire");
                T.Equal(0, rig.Bond.Reactors.ArmedCount, "then it is gone");

                ReactorDef third = Reactor(EdgeKind.Input, 3, new Effect(Rig.VHeal, amount: 1));
                Arm(rig, ref third, issuer: Rig.Dev);
                rig.Frame();
                T.Equal(1, rig.Bond.Reactors.ArmedCount, "armed");
                rig.Say(Rig.Dev, Rig.Cmd(Rig.VUndo, Who.None), rig.Ctx());
                rig.Frame();
                T.Equal(0, rig.Bond.Reactors.ArmedCount, "undo disarmed it");

                ReactorDef spare = Reactor(EdgeKind.Input, 9, new Effect(Rig.VHeal, amount: 1));
                int spareId = rig.Bond.DefineReactor(ref spare);
                T.Check(rig.Bond.UndefineReactor(spareId), "a definition nobody armed can be freed");
                spareId = rig.Bond.DefineReactor(ref spare);
                rig.Say(Rig.Dev, Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)spareId), rig.Ctx());
                rig.Frame();
                T.Check(!rig.Bond.UndefineReactor(spareId), "not while it is armed");
                rig.Say(Rig.Dev, Rig.Cmd(Rig.VUndo, Who.None), rig.Ctx());
                rig.Frame();
                T.Check(!rig.Bond.UndefineReactor(spareId), "not while a rewind could arm it again");
                rig.Frames(rig.Bond.Config.KeepBack + 2);
                T.Check(rig.Bond.UndefineReactor(spareId), "freed once it is out of the rewind window");
                spareId = rig.Bond.DefineReactor(ref spare);
                T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Dev, Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)spareId), rig.Ctx(), 3000).Verdict, "an unsure arm waits for confirm");
                T.Check(!rig.Bond.UndefineReactor(spareId), "not while an arm of it waits for confirm");
                rig.Bond.CancelPending(Rig.Dev);
                T.Check(rig.Bond.UndefineReactor(spareId), "freed once the confirm is cancelled");
                spareId = rig.Bond.DefineReactor(ref spare);
                BondCommand armLater = Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)spareId);
                BondContext later = rig.Ctx();
                T.Equal(Verdict.Accepted, rig.Bond.Admit(ref armLater, ref later, Rig.Dev, 10000, rig.World.Frame + 5).Verdict, "an arm for a later frame");
                T.Check(!rig.Bond.UndefineReactor(spareId), "not while an arm of it waits in the journal");
                T.Equal(spareId, rig.Bond.FindReactor(ref spare), "the same rule is found, not defined again");
                ReactorDef other = Reactor(EdgeKind.Input, 9, new Effect(Rig.VHeal, amount: 2));
                T.Equal(-1, rig.Bond.FindReactor(ref other), "a rule that differs is not");

                ReactorDef nuke = Reactor(EdgeKind.Input, 4, new Effect(Rig.VNuke, amount: 1000));
                T.Equal(-1, rig.Bond.DefineReactor(ref nuke), "a reactor cannot be given a verb outside its class");
                ReactorDef undo = Reactor(EdgeKind.Input, 4, new Effect(Rig.VUndo));
                T.Equal(-1, rig.Bond.DefineReactor(ref undo), "or a control verb");
                ReactorDef broken = Reactor(EdgeKind.Input, 4, new Effect(Rig.VHeal, amount: 1));
                broken.CondCount = 1; broken.C0 = Cond.Ratio(0, Cmp.Lt, 1, 0, 1);
                T.Equal(-1, rig.Bond.DefineReactor(ref broken), "or a zero denominator");

                ReactorDef tooMuch = Reactor(EdgeKind.Input, 5, new Effect(Rig.VSpeed, amount: 6000, arg0: MiniSv.Additive));
                Arm(rig, ref tooMuch);
                rig.Frame();
                rig.InputEdges.Add(new Edge(EdgeKind.Input, 5, 4));
                rig.Frames(2);
                T.Equal(500, rig.Speed(4), "limit of the verb table applies to reactors");
                T.Equal(1L, rig.Bond.Stats.DerivedRejected, "counted");

                ReactorDef onlyTemplate1 = Reactor(EdgeKind.Input, 6, new Effect(Rig.VRage), ClassKind.Template, 1);
                ReactorDef onlyUnit70 = Reactor(EdgeKind.Input, 6, new Effect(Rig.VXyz), ClassKind.Unit, 70);
                Arm(rig, ref onlyTemplate1);
                Arm(rig, ref onlyUnit70);
                rig.Frame();
                rig.InputEdges.Add(new Edge(EdgeKind.Input, 6, 10));
                rig.InputEdges.Add(new Edge(EdgeKind.Input, 6, 70));
                rig.Frames(2);
                T.Equal(0, rig.Lane(10, MiniSv.Rage), "template 0 does not match");
                T.Equal(1, rig.Lane(70, MiniSv.Rage), "template 1 matches");
                T.Equal(1, rig.Lane(70, MiniSv.CanXyz), "unit 70 matches");
                T.Equal(0, rig.Lane(10, MiniSv.CanXyz), "unit 10 does not");

                Edge* bad = stackalloc Edge[2];
                bad[0] = new Edge(EdgeKind.Input, 6, 71);
                bad[1] = new Edge(EdgeKind.Input, 6, 70);
                SvSink sink = new SvSink(rig.World);
                rig.Bond.Apply(rig.World.Frame, ref sink);
                uint ran = rig.World.Frame;
                rig.World.Step();
                SvReader reader = new SvReader(rig.World);
                T.Equal(FrameResult.EdgesNotSorted, rig.Bond.Observe(ran, bad, 2, ref reader), "unsorted edges are refused");
                T.Equal(0, rig.Bond.Derived.CountAt(ran + 1), "and nothing was scheduled");
                T.Equal(FrameResult.WrongFrame, rig.Bond.Observe(ran + 5, bad, 0, ref reader), "observe for the wrong frame is refused");
                T.Equal(FrameResult.WrongFrame, rig.Bond.Apply(ran + 5, ref sink), "apply out of sequence is refused");
            }
        }
    }
}
