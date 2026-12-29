namespace Bond.Tests
{
    static unsafe class PendingConfirmTests
    {
        public static void Expired_unit_sets_release_at_the_first_invalid_frame()
        {
            T.Begin(nameof(Expired_unit_sets_release_at_the_first_invalid_frame));
            BondConfig config = BondConfig.Default;
            config.Masks = 2;
            config.ChunkCount = 4;
            config.PendingConfirms = 2;
            config.ConfirmFrames = 2;
            using (Rig rig = new Rig(256, config))
            {
                rig.Frame();
                MaskStore masks = rig.Bond.Masks;
                ushort first = masks.Acquire();
                ChunkMask.SetChunks(masks.Words(first), 1, 1);
                BondContext ctx = rig.Ctx();
                ctx.SetMask = first;
                T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.Set, 10), ctx, 3000).Verdict, "first waits");
                masks.Release(first);
                rig.Frame();
                ushort second = masks.Acquire();
                ChunkMask.SetChunks(masks.Words(second), 2, 1);
                ctx = rig.Ctx();
                ctx.SetMask = second;
                T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Player, Rig.Cmd(Rig.VInvisible, Who.Set, 0, 60), ctx, 2000).Verdict, "second waits");
                masks.Release(second);

                rig.Frame();
                T.Equal(3u, rig.World.Frame, "first deadline");
                T.Check(rig.Bond.HasPending(Rig.Dev, 3), "first valid at deadline");
                T.Check(rig.Bond.HasPending(Rig.Player, 3), "second still valid");
                T.Equal(2, masks.LiveMasks, "both masks still retained");

                rig.Frame();
                T.Equal(4u, rig.World.Frame, "second deadline");
                T.Check(!rig.Bond.HasPending(Rig.Dev, 4), "expired first hidden");
                T.Check(rig.Bond.HasPending(Rig.Player, 4), "second valid at its deadline");
                T.Equal(1, masks.LiveMasks, "expired mask released without confirm");
                T.Equal(0, masks.RefCount(first), "expired first has no reference");
                ushort reused = masks.Acquire();
                T.Equal(first, reused, "first mask can be reused immediately");
                if (reused != BondIds.NoMask)
                {
                    ChunkMask.SetChunks(masks.Words(reused), 3, 1);
                    masks.Release(reused);
                }
                T.Equal(Reason.NothingToConfirm, rig.Bond.Confirm(Rig.Dev, 4).Reason, "expired confirmation rejected");
                T.Equal(Verdict.Accepted, rig.Bond.Confirm(Rig.Player, 4).Verdict, "neighbor accepted at deadline");
                rig.Frame();
                T.Equal(100, rig.Health(64), "first command never applied");
                T.Equal(100, rig.Health(128), "second changed only its flag");
                T.Equal(0, rig.Lane(64, MiniSv.Invisible), "first chunk unchanged");
                T.Equal(1, rig.Lane(128, MiniSv.Invisible), "second original chunk invisible");
                T.Equal(0, rig.Lane(192, MiniSv.Invisible), "reused mask contents not applied");
            }
        }

        public static void Expired_unconfirmed_input_does_not_resurrect_on_rewind()
        {
            T.Begin(nameof(Expired_unconfirmed_input_does_not_resurrect_on_rewind));
            BondConfig config = BondConfig.Default;
            config.Masks = 1;
            config.ChunkCount = 4;
            config.ConfirmFrames = 2;
            using (Rig rig = new Rig(256, config))
            {
                rig.Frame();
                MaskStore masks = rig.Bond.Masks;
                ushort mask = masks.Acquire();
                ChunkMask.SetChunks(masks.Words(mask), 1, 1);
                BondContext ctx = rig.Ctx();
                ctx.SetMask = mask;
                T.Equal(Verdict.NeedsConfirm, rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.Set, 10), ctx, 3000).Verdict, "waits");
                masks.Release(mask);
                rig.Frames(2);
                T.Check(rig.Bond.HasPending(Rig.Dev, 3), "valid at deadline");
                rig.Frame();
                ulong digest = rig.Digest();
                T.Equal(0, masks.LiveMasks, "expired input releases resources");
                T.Check(rig.Rewind(3), "rewind before expiry");
                T.Check(!rig.Bond.HasPending(Rig.Dev, 3), "expired input is not a journal entry");
                T.Equal(0, masks.LiveMasks, "rewind does not retain masks again");
                rig.Frame();
                T.Equal(digest, rig.Digest(), "replay preserves simulation state");
                T.Equal(0, masks.LiveMasks, "replay does not restore pending");
                T.Equal(100, rig.Health(64), "unconfirmed input never applied");
            }
        }

        public static void A_unit_set_is_held_only_while_its_confirm_waits()
        {
            T.Begin(nameof(A_unit_set_is_held_only_while_its_confirm_waits));
            BondConfig config = BondConfig.Default;
            config.Masks = 8;
            config.ChunkCount = 4;
            config.PendingConfirms = 2;
            config.ConfirmFrames = 1000;
            config.RateBurst = 0;
            ushort[] askers = { Rig.Dev, Rig.Player, Rig.Player2 };
            var rng = new Rng(0x119);
            int asked = 0, crowdedOut = 0;
            using (Rig rig = new Rig(256, config))
            {
                rig.Frame();
                MaskStore masks = rig.Bond.Masks;
                var waiting = new bool[askers.Length];
                for (int step = 0; step < 3000; step++)
                {
                    int who = rng.Below(askers.Length);
                    if (rng.Chance(75))
                    {
                        ushort set = masks.Acquire();
                        T.Check(set != BondIds.NoMask, "step " + step + ": a unit set is free");
                        ChunkMask.SetChunks(masks.Words(set), rng.Below(4), 1);
                        BondContext ctx = rig.Ctx();
                        ctx.SetMask = set;
                        AdmitResult result = askers[who] == Rig.Dev
                            ? rig.Say(Rig.Dev, Rig.Cmd(Rig.VHit, Who.Set, 10), ctx, 3000)
                            : rig.Say(askers[who], Rig.Cmd(Rig.VInvisible, Who.Set, 0, 60), ctx, 2000);
                        masks.Release(set);
                        T.Equal(Verdict.NeedsConfirm, result.Verdict, "step " + step + ": an unsure command on a set waits for a confirm");
                        int others = 0;
                        for (int i = 0; i < askers.Length; i++) if (i != who && waiting[i]) others++;
                        if (others >= config.PendingConfirms) crowdedOut++;
                        waiting[who] = true;
                        asked++;
                    }
                    else
                    {
                        rig.Bond.CancelPending(askers[who]);
                        waiting[who] = false;
                    }
                    T.Check(masks.LiveMasks <= config.PendingConfirms, "step " + step + ": " + masks.LiveMasks + " unit sets live, at most " + config.PendingConfirms + " confirms can wait");
                }
                for (int i = 0; i < askers.Length; i++) rig.Bond.CancelPending(askers[i]);
                T.Equal(0, masks.LiveMasks, "no confirm waits, so no unit set is held");
            }
            T.Check(asked > 1500 && crowdedOut > 300, "asked " + asked + ", a confirm crowded out another " + crowdedOut + " times");
        }
    }
}
