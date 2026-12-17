namespace Bond.Tests
{
    static unsafe class PendingConfirmTests
    {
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
