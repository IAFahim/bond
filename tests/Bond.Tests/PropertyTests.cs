using System;
using System.Collections.Generic;

namespace Bond.Tests
{
    /// <summary>
    /// The claims of the plan, as machine checks.
    ///   P1   replay: state depends only on the journal, not on how commands were admitted
    ///   P1b  arrival order and arrival time do not matter
    ///   P10  rewind and replay equals the straight run, frame by frame
    ///   P10b a late command plus a rewind equals the run that had it on time
    ///   P6   a grant that is revoked leaves no trace
    ///   P3   lowering is total: any bytes give a verdict, never a crash, never an op outside the limits
    ///   P4   no allocation on warm frames
    /// </summary>
    static unsafe class PropertyTests
    {
        const int Entities = 192;

        sealed class Session
        {
            public int Frames;
            public List<BondOp>[] Ops;
            public List<Edge>[] Inputs;
            public ulong[] Digest;
            public ulong[] InputHash;
            public long Commands, Accepted, Fires, Suppressed, Expired, Asked, Rejected;
        }

        static BondConfig Config()
        {
            BondConfig c = BondConfig.Default;
            c.KeepBack = 64;
            c.Grants = 4096;
            c.ReactorArms = 512;
            return c;
        }

        /// <summary>The same reactor definitions, in the same order, in every run (so they get the same ids).</summary>
        static int DefineReactors(Rig rig)
        {
            ReactorDef[] defs = new ReactorDef[9];

            // 0: WHEN health drops low, IF below 30% of max, THEN rage for 5 frames.
            defs[0].Edge = EdgeKind.EventEnter; defs[0].EdgeId = MiniSv.EvLowHealth;
            defs[0].CondCount = 1; defs[0].C0 = Cond.Ratio(MiniSv.Health, Cmp.Lt, 30, 100, MiniSv.MaxHealth);
            defs[0].EffectCount = 1; defs[0].E0 = new Effect(Rig.VRage, frames: 5);
            // 1: WHEN rage starts THEN +20% speed for 8 frames.
            defs[1].Edge = EdgeKind.EventEnter; defs[1].EdgeId = MiniSv.EvRaging;
            defs[1].EffectCount = 1; defs[1].E0 = new Effect(Rig.VSpeed, amount: 2000, frames: 8, arg0: MiniSv.Additive);
            // 2: WHEN rage ends THEN heal 10 and become vulnerable for 3 frames.
            defs[2].Edge = EdgeKind.EventLeave; defs[2].EdgeId = MiniSv.EvRaging;
            defs[2].EffectCount = 2; defs[2].E0 = new Effect(Rig.VHeal, amount: 10); defs[2].E1 = new Effect(Rig.VVulnerable, frames: 3);
            // 3: WHEN input 1, IF not invisible, THEN invisible for 4 frames.
            defs[3].Edge = EdgeKind.Input; defs[3].EdgeId = 1;
            defs[3].CondCount = 1; defs[3].C0 = Cond.Level(MiniSv.EvInvisible, false);
            defs[3].EffectCount = 1; defs[3].E0 = new Effect(Rig.VInvisible, frames: 4);
            // 4 and 5 feed each other: the depth cap has to cut them.
            defs[4].Edge = EdgeKind.EventEnter; defs[4].EdgeId = MiniSv.EvInvisible;
            defs[4].EffectCount = 1; defs[4].E0 = new Effect(Rig.VRevokeInvisible);
            defs[5].Edge = EdgeKind.EventLeave; defs[5].EdgeId = MiniSv.EvInvisible;
            defs[5].Class = ClassKind.Template; defs[5].ClassArg = 1;
            defs[5].EffectCount = 1; defs[5].E0 = new Effect(Rig.VInvisible, frames: 6);
            // 6: once: WHEN input 2, IF health above 50, THEN can do XYZ for 20 frames.
            defs[6].Edge = EdgeKind.Input; defs[6].EdgeId = 2; defs[6].Flags = ReactorFlags.Once;
            defs[6].CondCount = 1; defs[6].C0 = Cond.Value(MiniSv.Health, Cmp.Gt, 50);
            defs[6].EffectCount = 1; defs[6].E0 = new Effect(Rig.VXyz, frames: 20);
            // 7: held: WHEN a unit becomes vulnerable THEN +5% speed until it is not.
            defs[7].Edge = EdgeKind.EventEnter; defs[7].EdgeId = MiniSv.EvVulnerable; defs[7].Flags = ReactorFlags.Held;
            defs[7].EffectCount = 1; defs[7].E0 = new Effect(Rig.VSpeed, amount: 500, arg0: MiniSv.Additive);
            // 8: held once: WHEN rage starts THEN invisible until that rage ends, for the first unit only.
            defs[8].Edge = EdgeKind.EventEnter; defs[8].EdgeId = MiniSv.EvRaging; defs[8].Flags = ReactorFlags.Held | ReactorFlags.Once;
            defs[8].EffectCount = 1; defs[8].E0 = new Effect(Rig.VInvisible);

            for (int i = 0; i < defs.Length; i++) T.Equal(i, rig.Bond.DefineReactor(ref defs[i]), "reactor definition id");
            return defs.Length;
        }

        /// <summary>Everything that happens "from outside" in one frame, made from (seed, frame) only.</summary>
        static void Script(Rig rig, ulong seed, uint frame, List<Edge> inputs, Session stats, int definitions)
        {
            Rng rng = new Rng(seed * 1000003UL + frame);
            ushort[] issuers = { Rig.Designer, Rig.Dev, Rig.Player, Rig.Script, Rig.Player2 };

            int commands = rng.Below(100) < 55 ? rng.Range(1, 3) : 0;
            for (int i = 0; i < commands; i++)
            {
                ushort issuer = issuers[rng.Below(issuers.Length)];
                uint target = (uint)rng.Below(Entities);
                BondContext ctx = rig.Ctx(speaker: (uint)rng.Below(Entities), target: target);
                Who who = rng.Chance(75) ? Who.MyTarget : rng.Chance(50) ? Who.Me : Who.Selection;
                if (who == Who.Selection)
                {
                    ctx.SelectionCount = (ushort)rng.Range(2, 5);
                    for (int k = 0; k < ctx.SelectionCount; k++) ctx.Selection[k] = (uint)rng.Below(Entities);
                }
                int frames = rng.Chance(60) ? rng.Range(1, 40) : rng.Chance(10) ? 5000 : 0;
                int pick = rng.Below(100);
                BondCommand cmd;
                if (pick < 22) cmd = Rig.Cmd(Rig.VHit, who, rng.Range(1, 120));
                else if (pick < 34) cmd = Rig.Cmd(Rig.VHeal, who, rng.Range(1, 700));
                else if (pick < 48) cmd = Rig.Cmd(Rig.VSpeed, who, rng.Range(-6000, 6000), frames, (uint)rng.Below(4));
                else if (pick < 58) cmd = Rig.Cmd(Rig.VInvisible, who, 0, frames);
                else if (pick < 63) cmd = Rig.Cmd(Rig.VVulnerable, who, 0, frames);
                else if (pick < 68) cmd = Rig.Cmd(Rig.VRage, who, 0, frames);
                else if (pick < 72) cmd = Rig.Cmd(Rig.VXyz, who, 0, frames);
                else if (pick < 76) cmd = Rig.Cmd(Rig.VRevokeInvisible, who);
                else if (pick < 79) cmd = Rig.Cmd(Rig.VRevokeAny, who);
                else if (pick < 84) cmd = Rig.Cmd(Rig.VUndo, Who.None);
                else if (pick < 85) cmd = Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: issuers[rng.Below(issuers.Length)]);
                else if (pick < 91) cmd = Rig.Cmd(Rig.VArm, Who.None, 0, rng.Chance(80) ? rng.Range(5, 60) : 0, (uint)rng.Below(definitions + 1));
                else if (pick < 94) { ctx.PlaceX = rng.Range(-50, 50); ctx.PlaceY = rng.Range(-50, 50); cmd = Rig.Cmd(Rig.VMoveTo, who); }
                else if (pick < 97) cmd = Rig.Cmd(Rig.VAura, who, rng.Range(1, 120), frames);
                else if (pick < 99) cmd = Rig.Cmd(Rig.VNuke, who, rng.Range(1, 400));
                else cmd = Rig.Cmd(Rig.VQuery, who);

                AdmitResult r = rig.Say(issuer, cmd, ctx, rng.Below(10001));
                stats.Commands++;
                if (r.Verdict == Verdict.Accepted) stats.Accepted++;
                else if (r.Verdict == Verdict.Rejected) stats.Rejected++;
                else if (r.Verdict == Verdict.NeedsConfirm)
                {
                    stats.Asked++;
                    if (rng.Chance(60) && rig.Bond.Confirm(issuer, rig.World.Frame).Verdict == Verdict.Accepted) stats.Accepted++;
                }
            }

            int presses = rng.Below(4);
            for (int i = 0; i < presses; i++) inputs.Add(new Edge(EdgeKind.Input, (ushort)rng.Below(3), (uint)rng.Below(Entities)));
        }

        static List<BondOp> CopyFrame(Rig rig, uint frame)
        {
            var list = new List<BondOp>();
            Journal input = rig.Bond.Input;
            for (int node = input.First(frame); node >= 0; node = input.Next(node)) list.Add(*input.Op(node));
            return list;
        }

        /// <summary>The straight run. It records what a replay needs: the journal and the outside edges.</summary>
        static Session Straight(ulong seed, int frames, int inputDelay = 0)
        {
            Session s = new Session { Frames = frames, Ops = new List<BondOp>[frames], Inputs = new List<Edge>[frames],
                                      Digest = new ulong[frames], InputHash = new ulong[frames] };
            BondConfig config = Config();
            config.InputDelay = inputDelay;
            using (Rig rig = new Rig(Entities, config))
            {
                int definitions = DefineReactors(rig);
                for (uint f = 0; f < frames; f++)
                {
                    s.Inputs[f] = new List<Edge>();
                    Script(rig, seed, f, s.Inputs[f], s, definitions);
                    s.Ops[f] = CopyFrame(rig, f);
                    rig.InputEdges.AddRange(s.Inputs[f]);
                    rig.Frame();
                    s.Digest[f] = rig.Digest();
                    s.InputHash[f] = rig.Bond.Input.FrameHash(f);
                }
                BondStats stats = rig.Bond.Stats;
                s.Fires = stats.Fires; s.Suppressed = stats.Suppressed; s.Expired = stats.GrantsExpired;
                T.Equal(0L, rig.ObserveErrors, "observe errors");
            }
            return s;
        }

        /// <summary>Splits a frame's ops into commands and stores them as ops from elsewhere, optionally shuffled.</summary>
        static void Feed(Rig rig, List<BondOp> ops, ref Rng rng, bool shuffle, bool expectLate = false)
        {
            var commands = new List<BondOp[]>();
            int i = 0;
            while (i < ops.Count)
            {
                int j = i;
                while (j < ops.Count && ops[j].Issuer == ops[i].Issuer && ops[j].Seq == ops[i].Seq) j++;
                commands.Add(ops.GetRange(i, j - i).ToArray());
                i = j;
            }
            if (shuffle)
                for (int k = commands.Count - 1; k > 0; k--) { int o = rng.Below(k + 1); BondOp[] t = commands[k]; commands[k] = commands[o]; commands[o] = t; }
            foreach (BondOp[] command in commands)
            {
                fixed (BondOp* p = command)
                {
                    JournalAdd add = rig.Bond.AddRemote(p, command.Length);
                    T.Equal(expectLate ? JournalAdd.OkLate : JournalAdd.Ok, add, "remote command stored");
                }
            }
        }

        // ------------------------------------------------------------------ P1

        public static void Replay_needs_only_the_journal()
        {
            T.Begin("P1 replay");
            long fires = 0, suppressed = 0, accepted = 0, expired = 0;
            for (ulong seed = 1; seed <= 5; seed++)
            {
                Session a = Straight(seed, 600);
                fires += a.Fires; suppressed += a.Suppressed; accepted += a.Accepted; expired += a.Expired;

                // The replay never calls Admit: no model, no context, no confidence. Only ops and outside edges.
                using (Rig rig = new Rig(Entities, Config()))
                {
                    DefineReactors(rig);
                    Rng none = new Rng(0);
                    for (uint f = 0; f < a.Frames; f++)
                    {
                        Feed(rig, a.Ops[f], ref none, false);
                        rig.InputEdges.AddRange(a.Inputs[f]);
                        rig.Frame();
                        T.Equal(a.Digest[f], rig.Digest(), "digest at frame " + f);
                        T.Equal(a.InputHash[f], rig.Bond.Input.FrameHash(f), "journal hash at frame " + f);
                    }
                }
            }
            // The sessions must really exercise the machinery, or the equalities above mean little.
            T.Check(accepted > 1000, "many commands accepted (" + accepted + ")");
            T.Check(fires > 300, "many reactor fires (" + fires + ")");
            T.Check(suppressed > 0, "the depth cap was hit (" + suppressed + ")");
            T.Check(expired > 200, "many grants expired by themselves (" + expired + ")");
        }

        public static void Arrival_order_and_time_do_not_matter()
        {
            T.Begin("P1b arrival order");
            for (ulong seed = 11; seed <= 14; seed++)
            {
                Session a = Straight(seed, 400);
                using (Rig rig = new Rig(Entities, Config()))
                {
                    DefineReactors(rig);
                    Rng rng = new Rng(seed);
                    const int ahead = 5;                    // commands reach this machine up to 5 frames early, in any order
                    for (uint f = 0; f < ahead && f < a.Frames; f++) Feed(rig, a.Ops[f], ref rng, true);
                    for (uint f = 0; f < a.Frames; f++)
                    {
                        if (f + ahead < a.Frames) Feed(rig, a.Ops[f + ahead], ref rng, true);
                        rig.InputEdges.AddRange(a.Inputs[f]);
                        rig.Frame();
                        T.Equal(a.Digest[f], rig.Digest(), "digest at frame " + f);
                        T.Equal(a.InputHash[f], rig.Bond.Input.FrameHash(f), "journal hash at frame " + f);
                    }
                }
            }
        }

        public static void Input_delay_changes_when_not_what()
        {
            T.Begin("input delay");
            // With an input delay the same script gives a different session (commands land later), but it is
            // still a pure function of its journal: replay equals straight.
            Session a = Straight(21, 300, inputDelay: 3);
            BondConfig config = Config();
            config.InputDelay = 3;
            using (Rig rig = new Rig(Entities, config))
            {
                DefineReactors(rig);
                Rng none = new Rng(0);
                for (uint f = 0; f < a.Frames; f++)
                {
                    Feed(rig, a.Ops[f], ref none, false);
                    rig.InputEdges.AddRange(a.Inputs[f]);
                    rig.Frame();
                    T.Equal(a.Digest[f], rig.Digest(), "digest at frame " + f);
                }
            }
            T.Check(a.Accepted > 50, "commands accepted");
        }

        // ------------------------------------------------------------------ P10

        public static void Rewind_and_replay_equals_straight()
        {
            T.Begin("P10 rewind");
            long rewinds = 0, replayed = 0;
            for (ulong seed = 31; seed <= 36; seed++)
            {
                const int frames = 500;
                Session a = Straight(seed, frames);
                Session unused = new Session();
                using (Rig rig = new Rig(Entities, Config()))
                {
                    int definitions = DefineReactors(rig);
                    Rng rng = new Rng(seed ^ 0xABCDEF);
                    var inputs = new List<Edge>[frames];
                    ulong[] digest = new ulong[frames];
                    bool[] seen = new bool[frames];
                    uint f = 0, high = 0;
                    while (f < frames)
                    {
                        if (inputs[f] == null)
                        {
                            inputs[f] = new List<Edge>();
                            Script(rig, seed, f, inputs[f], unused, definitions);     // admitted once, the first time we get here
                        }
                        rig.InputEdges.AddRange(inputs[f]);
                        rig.Frame();
                        ulong d = rig.Digest();
                        if (seen[f]) { T.Equal(digest[f], d, "frame " + f + " run again gives the same digest"); replayed++; }
                        else T.Equal(a.InputHash[f], rig.Bond.Input.FrameHash(f), "frame " + f + ": the same commands, byte for byte, as the run that never rewound");
                        digest[f] = d;
                        seen[f] = true;
                        f++;
                        if (f > high) high = f;
                        // The window is anchored at the furthest frame ever run: 64 frames behind it stay rewindable.
                        uint oldest = high > 65 ? high - 65 : 0;
                        if (f < frames && f > oldest && rng.Chance(5))
                        {
                            uint reach = rng.Chance(12) ? 64u : 20u;
                            uint back = (uint)rng.Range(1, (int)Math.Min(f - oldest, reach));
                            T.Check(rig.Rewind(f - back), "rewind " + back + " frames from " + f);
                            f -= back;
                            rewinds++;
                        }
                    }
                    for (uint i = 0; i < frames; i++) T.Equal(a.Digest[i], digest[i], "frame " + i + " equals the run that never rewound");
                    T.Check(!rig.Bond.Rewind(f - 70), "a rewind beyond the window is refused");
                    T.Check(!rig.Bond.Rewind(f + 1), "a rewind into the future is refused");
                }
            }
            T.Check(rewinds > 100 && replayed > 2000, "many rewinds (" + rewinds + ") and replayed frames (" + replayed + ")");
        }

        public static void A_late_command_plus_rewind_equals_on_time()
        {
            T.Begin("P10b late command");
            int tried = 0;
            for (ulong seed = 41; seed <= 46; seed++)
            {
                const int frames = 300;
                Session a = Straight(seed, frames);
                Rng rng = new Rng(seed);

                // Pick one command; this machine will hear of it up to 30 frames too late.
                uint at = 0;
                for (int attempt = 0; attempt < 200; attempt++) { at = (uint)rng.Range(20, frames - 60); if (a.Ops[at].Count > 0) break; }
                if (a.Ops[at].Count == 0) continue;
                BondOp first = a.Ops[at][rng.Below(a.Ops[at].Count)];
                var late = a.Ops[at].FindAll(o => o.Issuer == first.Issuer && o.Seq == first.Seq);
                var onTime = a.Ops[at].FindAll(o => !(o.Issuer == first.Issuer && o.Seq == first.Seq));
                uint hears = at + (uint)rng.Range(1, 30);
                tried++;

                using (Rig rig = new Rig(Entities, Config()))
                {
                    DefineReactors(rig);
                    Rng none = new Rng(0);
                    for (uint f = 0; f < frames; f++)
                    {
                        if (f == hears)
                        {
                            Feed(rig, late, ref none, false, expectLate: true);
                            T.Check(rig.Rewind(at), "rewind to the frame of the late command");
                            for (uint g = at; g < f; g++)
                            {
                                rig.InputEdges.AddRange(a.Inputs[g]);
                                rig.Frame();
                                T.Equal(a.Digest[g], rig.Digest(), "replayed frame " + g + " now matches the on-time run");
                            }
                        }
                        Feed(rig, f == at ? onTime : a.Ops[f], ref none, false);
                        rig.InputEdges.AddRange(a.Inputs[f]);
                        rig.Frame();
                        if (f < at || f >= hears) T.Equal(a.Digest[f], rig.Digest(), "digest at frame " + f);
                    }
                }
            }
            T.Check(tried >= 4, "late commands tried (" + tried + ")");
        }

        // ------------------------------------------------------------------ P6

        public static void A_revoked_grant_leaves_no_trace()
        {
            T.Begin("P6 grants reverse");
            for (ulong seed = 51; seed <= 58; seed++)
            {
                ulong[] with = new ulong[80], without = new ulong[80];
                for (int pass = 0; pass < 2; pass++)
                {
                    using (Rig rig = new Rig(Entities, Config()))
                    {
                        Rng rng = new Rng(seed);
                        for (uint f = 0; f < 80; f++)
                        {
                            // Background traffic, the same in both passes, from issuers the extra grants never touch.
                            for (int i = rng.Below(3); i > 0; i--)
                            {
                                uint target = (uint)rng.Below(Entities);
                                int pick = rng.Below(4);
                                if (pick == 0) rig.SayTo(Rig.Dev, Rig.VHit, target, rng.Range(1, 60));
                                else if (pick == 1) rig.SayTo(Rig.Dev, Rig.VHeal, target, rng.Range(1, 60));
                                else if (pick == 2) rig.SayTo(Rig.Dev, Rig.VSpeed, target, rng.Range(1, 3000), rng.Range(1, 30));
                                else rig.SayTo(Rig.Player, Rig.VInvisible, target, 0, rng.Range(1, 30));
                            }
                            if (pass == 0)
                            {
                                Rng extra = new Rng(seed * 31 + f);
                                if (f >= 10 && f < 30)
                                {
                                    // Extra grants of every kind, some timed, on units that also get background traffic.
                                    uint target = (uint)extra.Below(Entities);
                                    int frames = extra.Chance(50) ? extra.Range(1, 12) : 0;
                                    int kind = extra.Below(4);
                                    if (kind == 0) rig.SayTo(Rig.Player2, Rig.VVulnerable, target, 0, frames);
                                    else if (kind == 1) rig.SayTo(Rig.Script, Rig.VSpeed, target, extra.Range(-3000, 3000) | 1, frames, (uint)extra.Below(3));
                                    else if (kind == 2) rig.SayTo(Rig.Player2, Rig.VAura, target, extra.Range(1, 100), frames);
                                    else rig.SayTo(Rig.Player2, Rig.VXyz, target, 0, frames);
                                }
                                if (f == 40)
                                {
                                    while (rig.Say(Rig.Designer, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Player2), rig.Ctx()).Reason == Reason.More) { }
                                    while (rig.Say(Rig.Designer, Rig.Cmd(Rig.VRevokeAll, Who.None, arg0: Rig.Script), rig.Ctx()).Reason == Reason.More) { }
                                }
                            }
                            rig.Frame();
                            (pass == 0 ? with : without)[f] = rig.Digest();
                        }
                    }
                }
                bool differed = false;
                for (int f = 10; f < 40; f++) differed |= with[f] != without[f];
                T.Check(differed, "the extra grants really changed the world while they were on");
                for (int f = 42; f < 80; f++) T.Equal(without[f], with[f], "frame " + f + ": as if the grants had never been made");
            }
        }

        // ------------------------------------------------------------------ P3, P7

        public static void Lowering_is_total_and_inside_the_limits()
        {
            T.Begin("P3 totality fuzz");
            long accepted = 0, rejected = 0, ops = 0;
            long[] reasons = new long[32];
            using (Rig rig = new Rig(Entities, Config()))
            {
                DefineReactors(rig);
                Rng rng = new Rng(2024);
                byte* raw = stackalloc byte[sizeof(BondCommand) + sizeof(BondContext)];
                for (int i = 0; i < 400000; i++)
                {
                    for (int k = 0; k < sizeof(BondCommand) + sizeof(BondContext); k++) raw[k] = (byte)rng.Next();
                    BondCommand cmd = *(BondCommand*)raw;
                    BondContext ctx = *(BondContext*)(raw + sizeof(BondCommand));
                    if (rng.Chance(40))
                    {
                        // A well-formed command, and three times in ten one byte of it is then damaged.
                        ctx = rig.Ctx(speaker: (uint)rng.Below(Entities), target: (uint)rng.Below(Entities));
                        int frames = rng.Chance(60) ? rng.Range(1, 60) : 0;
                        switch (rng.Below(12))
                        {
                            case 0: cmd = Rig.Cmd(Rig.VHit, Who.MyTarget, rng.Range(1, 100)); break;
                            case 1: cmd = Rig.Cmd(Rig.VHeal, Who.Me, rng.Range(1, 900)); break;
                            case 2: cmd = Rig.Cmd(Rig.VSpeed, Who.MyTarget, rng.Range(1, 5000), frames, (uint)rng.Below(3)); break;
                            case 3: cmd = Rig.Cmd(Rig.VInvisible, Who.MyTarget, 0, frames); break;
                            case 4: cmd = Rig.Cmd(Rig.VXyz, Who.Me, 0, frames); break;
                            case 5: cmd = Rig.Cmd(Rig.VRevokeInvisible, Who.MyTarget); break;
                            case 6: cmd = Rig.Cmd(Rig.VUndo, Who.None); break;
                            case 7: cmd = Rig.Cmd(Rig.VArm, Who.None, 0, rng.Range(5, 60), (uint)rng.Below(7)); break;
                            case 8: cmd = Rig.Cmd(Rig.VMoveTo, Who.MyTarget); break;
                            case 9: cmd = Rig.Cmd(Rig.VAura, Who.MyTarget, rng.Range(1, 100), frames); break;
                            case 10: cmd = Rig.Cmd(Rig.VRevokeAny, Who.MyTarget); break;
                            default: cmd = Rig.Cmd(Rig.VQuery, Who.MyTarget); break;
                        }
                        if (rng.Chance(30))
                        {
                            *(BondCommand*)raw = cmd;
                            *(BondContext*)(raw + sizeof(BondCommand)) = ctx;
                            raw[rng.Below(sizeof(BondCommand) + sizeof(BondContext))] = (byte)rng.Next();
                            cmd = *(BondCommand*)raw;
                            ctx = *(BondContext*)(raw + sizeof(BondCommand));
                        }
                    }
                    // Random bytes almost never hit a real verb. Steer some fields into range so the deep paths run too.
                    else if (rng.Chance(85)) cmd.Verb = (ushort)rng.Below(Rig.VerbCount + 2);
                    bool wild = cmd.Reserved != 0 || (uint)cmd.Presence > 15;      // (a cheap way to tell the raw ones apart)
                    if (wild && rng.Chance(80)) cmd.Who = (Who)rng.Below((int)Who.Count + 1);
                    if (wild && rng.Chance(60)) cmd.Amount = rng.Chance(50) ? rng.Range(1, 100) : rng.Range(-7000, 7000);
                    if (wild && rng.Chance(60)) cmd.Frames = rng.Range(-5, 700);
                    if (wild && rng.Chance(60)) cmd.Arg0 = (uint)rng.Below(9);
                    if (wild && rng.Chance(70)) { ctx.SelectionCount = (ushort)rng.Below(20); ctx.SubmitFrame = rig.World.Frame; }
                    if (wild && rng.Chance(70)) { ctx.Target = (uint)rng.Below(Entities + 5); ctx.Speaker = (uint)rng.Below(Entities + 5); }
                    ushort issuer = rng.Chance(45) ? Rig.Script : rng.Chance(80) ? (ushort)rng.Below(6) : (ushort)rng.Next();
                    int confidence = rng.Chance(50) ? 10000 : rng.Chance(60) ? rng.Below(10001) : (int)rng.Next();

                    uint now = rig.World.Frame;
                    AdmitResult r = rig.Bond.Admit(ref cmd, ref ctx, issuer, confidence, now);
                    reasons[(int)r.Reason & 31]++;
                    if (r.Verdict == Verdict.NeedsConfirm && rng.Chance(50)) r = rig.Bond.Confirm(issuer, now);
                    if (r.Verdict != Verdict.Accepted) { rejected++; }
                    else if (r.Ops == 0) { accepted++; T.Check(rig.Verb(r.Verb)->Recipe == Recipe.Query, "only a question is accepted with no ops"); }
                    else
                    {
                        accepted++;
                        // Whatever was journaled must be inside the limits of its verb. Check the ops themselves.
                        VerbRow* row = rig.Verb(r.Verb);
                        int found = 0;
                        Journal input = rig.Bond.Input;
                        for (int node = input.First(r.Frame); node >= 0; node = input.Next(node))
                        {
                            BondOp* op = input.Op(node);
                            if (op->Issuer != issuer || op->Seq != r.Seq) continue;
                            found++;
                            ops++;
                            T.Check(op->Verb == r.Verb, "op carries its verb");
                            T.Check(op->Frame >= now && op->Frame <= now + (uint)rig.Bond.Config.InputDelay + (uint)rig.Bond.Config.MaxDefer, "frame inside the allowed delay");
                            switch (op->Kind)
                            {
                                case OpKind.Send:
                                    T.Check(row->Recipe == Recipe.Send || row->Recipe == Recipe.FlagGrant, "a record only from a record verb");
                                    T.Check(row->Recipe == Recipe.FlagGrant ? op->Amount == 1 : op->Amount >= row->Min && op->Amount <= row->Max && op->Amount != 0, "record amount inside limits");
                                    T.Check(op->RecordChannel == row->Channel && op->B == 1, "record channel and hits from the table");
                                    break;
                                case OpKind.StatAdd:
                                    T.Check(row->Recipe == Recipe.StatGrant, "a stat op only from a stat verb");
                                    T.Check(op->Amount >= row->Min && op->Amount <= row->Max && op->Amount != 0, "stat amount inside limits");
                                    T.Check(op->A == row->A && ((row->ShapeMask >> op->Shape) & 1) != 0 && op->Layer == row->Layer, "stat, shape and layer from the table");
                                    T.Check(op->Grant != 0, "a stat op always has a grant to take it back");
                                    break;
                                case OpKind.GrantOpen:
                                {
                                    uint expire = (uint)op->Amount;
                                    T.Check(expire == 0 || (expire > op->Frame && expire - op->Frame <= (uint)row->MaxFrames), "duration inside limits");
                                    T.Check(op->Grant != 0 && (op->Grant >> 23) == issuer, "grant id belongs to the issuer");
                                    break;
                                }
                                case OpKind.GrantClose:
                                    T.Check(row->Recipe == Recipe.Revoke || row->Recipe == Recipe.Undo || row->Recipe == Recipe.RevokeAll, "a close only from a control verb");
                                    break;
                                default:
                                    T.Check(op->Kind >= OpKind.HostFirst && op->Kind == row->HostKind, "a host op only of the verb's host kind");
                                    if (row->Recipe == Recipe.HostGrant) T.Check(op->Amount >= row->Min && op->Amount <= row->Max, "host amount inside limits");
                                    break;
                            }
                            T.Check(((row->IssuerClasses >> rig.ClassOf(issuer)) & 1) != 0, "the issuer's class may use the verb");
                        }
                        T.Check(found == r.Ops && found <= BondIds.MaxOpsPerCommand, "every op of the command is in the journal, and no more");
                        T.Check(r.Targets <= row->MaxTargets, "target count inside the limit");
                    }
                    if (i % 16 == 0) { rig.InputEdges.Add(new Edge(EdgeKind.Input, (ushort)rng.Below(3), (uint)rng.Below(Entities))); rig.Frame(); }
                }
                T.Equal(0L, rig.ObserveErrors, "observe errors");
            }
            T.Check(accepted > 50000 && rejected > 50000, "both outcomes are common (accepted " + accepted + ", rejected " + rejected + ")");
            int kinds = 0;
            for (int i = 0; i < reasons.Length; i++) if (reasons[i] > 0) kinds++;
            System.Text.StringBuilder line = new System.Text.StringBuilder("        reasons:");
            for (int i = 0; i < reasons.Length; i++) if (reasons[i] > 0) line.Append(" " + (Reason)i + "=" + reasons[i]);
            Console.WriteLine(line.ToString());
            T.Check(kinds >= 16, "many different reasons were hit (" + kinds + ")");
            T.Check(ops > 30000, "ops checked (" + ops + ")");
        }

        public static void Hostile_ops_from_elsewhere_cannot_break_apply()
        {
            T.Begin("P3 hostile remote ops");
            using (Rig rig = new Rig(Entities, Config()))
            {
                DefineReactors(rig);
                Rng rng = new Rng(77);
                BondOp* ops = stackalloc BondOp[8];
                long stored = 0;
                for (int i = 0; i < 60000; i++)
                {
                    int count = rng.Range(1, 6);
                    uint frame = rig.World.Frame + (uint)rng.Below(4);
                    ushort issuer = (ushort)rng.Next();
                    uint seq = (uint)rng.Next();
                    for (int k = 0; k < count; k++)
                    {
                        byte* b = (byte*)(ops + k);
                        for (int j = 0; j < sizeof(BondOp); j++) b[j] = (byte)rng.Next();
                        ops[k].Frame = frame; ops[k].Issuer = issuer; ops[k].Seq = seq;
                        if (rng.Chance(70)) ops[k].Kind = (OpKind)new[] { 1, 2, 3, 16, 17, 64, 65, 66, 0, 99 }[rng.Below(10)];
                        if (rng.Chance(60)) ops[k].Flags &= ~OpFlags.Masked;
                        if (rng.Chance(50)) ops[k].Verb = (ushort)rng.Below(Rig.VerbCount);
                        if (rng.Chance(50)) ops[k].A = (ushort)rng.Below(6);
                        if (rng.Chance(50)) ops[k].Target = (uint)rng.Below(Entities);
                        if (rng.Chance(30)) ops[k].Amount = (int)(frame + (uint)rng.Below(20));
                        if (rng.Chance(30)) ops[k].Grant = (uint)rng.Range(1, 40);
                    }
                    JournalAdd add = rig.Bond.AddRemote(ops, count);
                    if (add == JournalAdd.Ok || add == JournalAdd.OkLate) stored++;
                    if (i % 6 == 0) { rig.InputEdges.Add(new Edge(EdgeKind.Input, (ushort)rng.Below(3), (uint)rng.Below(Entities))); rig.Frame(); }
                }
                T.Check(stored > 20000, "many hostile commands were stored and applied (" + stored + ")");
                T.Check(rig.Bond.Ledger.LiveCount <= rig.Bond.Ledger.Capacity, "ledger inside its capacity");
                T.Check(rig.Bond.Stats.GrantsDropped > 0 || rig.Bond.Stats.GrantsOpened > 0, "grant paths ran");
                T.Check(rig.Rewind(rig.World.Frame - 20), "and the state still rewinds");
                rig.Frames(30);
            }
        }

        // ------------------------------------------------------------------ P4

        struct CountSink : IOpSink
        {
            public long Ops;
            public void Op(ref BondOp op) { Ops++; }
            public void MaskedOp(ref BondOp op, ulong* words, int chunkCount) { Ops++; }
        }

        /// <summary>A reader with no managed state: values are a hash of (slot, lane, frame).</summary>
        struct HashReader : IStateReader
        {
            public uint Frame;
            public int Read(uint slot, ushort lane) { return (int)(Hash64.Mix(((ulong)slot << 20) ^ ((ulong)lane << 8) ^ Frame) % 200); }
            public bool Level(uint slot, ushort eventId) { return (Hash64.Mix(((ulong)slot << 20) ^ eventId ^ ((ulong)Frame << 40)) & 1) != 0; }
            public int TemplateOf(uint slot) { return (int)(slot / 64 % 3); }
        }

        public static void Warm_frames_allocate_nothing()
        {
            T.Begin("P4 zero allocation");
            using (Rig rig = new Rig(Entities, Config()))
            {
                DefineReactors(rig);
                BondLoop bond = rig.Bond;
                for (uint d = 0; d < 7; d++)
                {
                    BondCommand arm = Rig.Cmd(Rig.VArm, Who.None, arg0: d);
                    BondContext none = BondContext.Empty(0);
                    bond.Admit(ref arm, ref none, Rig.Designer, 10000, 0);
                }
                const int edgeCount = 64;
                Edge* edges = stackalloc Edge[edgeCount];
                Edge* scratch = stackalloc Edge[edgeCount];
                CountSink sink = default;
                HashReader reader = default;
                Rng rng = new Rng(9);
                long allocated = 0, measuredFrames = 0;
                uint frame = 0;
                for (int step = 0; step < 6000; step++)
                {
                    bool measure = step >= 1500;      // let the JIT finish its tiering first
                    long before = GC.GetAllocatedBytesForCurrentThread();

                    for (int i = 0; i < 3; i++)
                    {
                        BondCommand cmd = default;
                        cmd.Who = Who.MyTarget;
                        int pick = (int)(rng.Next() % 6);
                        cmd.Verb = pick == 0 ? Rig.VHit : pick == 1 ? Rig.VSpeed : pick == 2 ? Rig.VInvisible : pick == 3 ? Rig.VUndo : pick == 4 ? Rig.VAura : Rig.VRevokeInvisible;
                        if (cmd.Verb == Rig.VUndo) cmd.Who = Who.None;
                        cmd.Amount = 1 + (int)(rng.Next() % 90); cmd.Frames = 1 + (int)(rng.Next() % 30);
                        cmd.Presence = Has.Amount | (cmd.Verb == Rig.VHit ? Has.None : Has.Frames);
                        if (cmd.Verb == Rig.VUndo || cmd.Verb == Rig.VRevokeInvisible) cmd.Presence = Has.None;
                        BondContext ctx = BondContext.Empty(frame);
                        ctx.Target = (uint)(rng.Next() % Entities);
                        bond.Admit(ref cmd, ref ctx, Rig.Script, 10000, frame);
                    }
                    bond.Apply(frame, ref sink);
                    for (int i = 0; i < edgeCount; i++)
                        edges[i] = new Edge((EdgeKind)(1 + rng.Next() % 3), (ushort)(rng.Next() % 4), (uint)(rng.Next() % Entities));
                    Edges.Sort(edges, edgeCount, scratch);
                    reader.Frame = frame;
                    bond.Observe(frame, edges, edgeCount, ref reader);
                    frame++;
                    if (step % 50 == 49) { bond.Rewind(frame - 5); frame -= 5; }

                    if (measure) { allocated += GC.GetAllocatedBytesForCurrentThread() - before; measuredFrames++; }
                }
                BondStats stats = bond.Stats;
                T.Equal(0L, allocated, "bytes allocated over " + measuredFrames + " warm frames");
                T.Check(stats.Fires > 1000 && stats.GrantsOpened > 1000 && stats.GrantsExpired > 100, "the frames were busy (fires " + stats.Fires + ", grants " + stats.GrantsOpened + ")");
                T.Check(sink.Ops > 5000, "ops reached the sink (" + sink.Ops + ")");
            }
        }
    }
}
