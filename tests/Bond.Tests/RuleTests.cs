using System;
using System.Collections.Generic;
using System.Text;
using Bond.Author;

namespace Bond.Tests
{
    static unsafe class RuleTests
    {

        static string Text(ref ReactorDef d)
        {
            Span<byte> buffer = stackalloc byte[1024];
            ToyNames names = default;
            TextResult r = RuleText.Write(ref d, buffer, ref names);
            return r.Ok ? Encoding.UTF8.GetString(buffer.Slice(0, r.Position)) : "<" + r.Error + ">";
        }

        static TextResult Parse(string text, out ReactorDef d)
        {
            ToyNames names = default;
            return RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out d);
        }

        static uint NamesFor(EdgeKind kind)
        {
            switch (kind)
            {
                case EdgeKind.EventEnter:
                case EdgeKind.EventLeave: return ToyNames.CountOf(NameKind.Event);
                case EdgeKind.Input: return ToyNames.CountOf(NameKind.Input);
                case EdgeKind.ClipStart:
                case EdgeKind.ClipEnd: return ToyNames.CountOf(NameKind.Clip);
                case EdgeKind.ContactEnter:
                case EdgeKind.ContactLeave: return ToyNames.CountOf(NameKind.Touch);
                case EdgeKind.TriggerEnter:
                case EdgeKind.TriggerLeave: return ToyNames.CountOf(NameKind.Trigger);
                case EdgeKind.ValueDrop:
                case EdgeKind.ValueRise: return ToyNames.CountOf(NameKind.Lane);
                default: return ToyNames.CountOf(NameKind.Area);
            }
        }

        static ReactorDef RandomDef(ref Rng rng, bool small, bool dirty)
        {
            ushort[] lanes = small ? new ushort[] { 0, 1 } : new ushort[] { MiniSv.Health, MiniSv.Rage, MiniSv.MaxHealth, MiniSv.MoveSpeed };
            int events = small ? 2 : 4;
            ReactorDef d = default;
            d.Edge = (EdgeKind)(1 + rng.Below((int)EdgeKind.Count - 1));
            d.EdgeId = (ushort)rng.Below((int)NamesFor(d.Edge));
            switch (rng.Below(5))
            {
                case 0: d.Class = ClassKind.Unit; d.ClassArg = small ? (uint)(7 + rng.Below(2)) : (uint)rng.Below(300); break;
                case 1: d.Class = ClassKind.Template; d.ClassArg = small ? (uint)(1 + rng.Below(2)) : (uint)rng.Below(3); break;
                case 2: d.Class = ClassKind.Holds; d.ClassArg = lanes[rng.Below(lanes.Length)]; break;
                default: d.Class = ClassKind.Any; if (dirty) d.ClassArg = (uint)rng.Below(9); break;
            }
            d.CondCount = (byte)rng.Below(5);
            Cond* c = &d.C0;
            for (int i = 0; i < d.CondCount; i++)
            {
                ushort lane = lanes[rng.Below(lanes.Length)];
                Cmp op = (Cmp)rng.Below(6);
                int roll = rng.Below(10);
                if (roll < 5)
                {
                    int v = small ? rng.Range(-3, 3) : rng.Range(-1000, 1000);
                    if (!small && rng.Chance(3)) v = rng.Chance(50) ? int.MaxValue : int.MinValue;
                    c[i] = Cond.Value(lane, op, v);
                    if (dirty) { c[i].Den = rng.Range(-5, 5); c[i].B = (ushort)rng.Below(4); }
                }
                else if (roll < 8)
                {
                    int num = small ? rng.Range(-3, 3) : rng.Range(-5, 100), den = small ? rng.Range(1, 4) : rng.Range(1, 100);
                    c[i] = Cond.Ratio(lane, op, num, den, lanes[rng.Below(lanes.Length)]);
                }
                else
                {
                    c[i] = Cond.Level((ushort)rng.Below(events), rng.Chance(50));
                    if (dirty) { c[i].Op = op; if (c[i].Num != 0) c[i].Num = rng.Range(1, 9); }
                }
                if (dirty) c[i].Reserved = (ushort)rng.Below(3);
            }
            d.EffectCount = (byte)(rng.Chance(60) ? 1 : 1 + rng.Below(4));
            Effect* e = &d.E0;
            for (int i = 0; i < d.EffectCount; i++)
            {
                e[i] = new Effect((ushort)rng.Below(Rig.VerbCount), rng.Chance(50) ? 0 : rng.Range(-50, 50),
                                  rng.Chance(50) ? 0 : rng.Range(-2, 40), rng.Chance(80) ? EffectTo.Self : EffectTo.Other,
                                  rng.Chance(85) ? 0u : (uint)rng.Below(5));
                if (dirty) e[i].Reserved = (byte)rng.Below(3);
            }
            if (rng.Chance(20)) d.Flags = ReactorFlags.Once;
            if (RuleForm.EndOf(d.Edge) != EdgeKind.None && rng.Chance(25)) d.Flags |= ReactorFlags.Held;
            if (dirty && rng.Chance(30)) d.Flags |= (ReactorFlags)0x40;
            return d;
        }

        static uint ArmRule(Rig rig, ref ReactorDef def)
        {
            int id = rig.Bond.DefineReactor(ref def);
            T.Check(id >= 0, "definition accepted");
            AdmitResult r = rig.Say(Rig.Designer, Rig.Cmd(Rig.VArm, Who.None, arg0: (uint)id), rig.Ctx());
            T.Equal(Verdict.Accepted, r.Verdict, "arm accepted");
            return r.FirstGrant;
        }

        public static void A_sentence_becomes_a_live_rule()
        {
            T.Begin("rule from clauses");
            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.FillCauses();
                BondTables tables = rig.Tables;
                const ushort Hit = 0;
                const ushort Weapon = MiniSv.Rage;

                RuleDraft draft = default;
                T.Equal(RuleOpen.Trigger | RuleOpen.Effect | RuleOpen.Who, draft.Open(ref tables), "an empty draft: everything is open");
                T.Equal(RuleReason.None, draft.When(EdgeKind.Input, Hit), "rule_when(is_hit)");
                T.Equal(RuleReason.None, draft.IfPercent(MiniSv.Health, Cmp.Lt, 20, MiniSv.MaxHealth), "rule_if_value(Health, below, 20, percent_of, MaxHealth)");
                T.Equal(RuleReason.None, draft.IfHas(Weapon), "rule_if_has(this_weapon)");
                T.Equal(RuleReason.None, draft.Then(Rig.VXyz), "rule_then(unlock, XYZ)");
                T.Equal(RuleOpen.Who | RuleOpen.Hold, draft.Open(ref tables), "the sentence did not say who, or for how long");
                T.Equal(RuleReason.None, draft.HoldAs(Hold.Frames, 30), "the speaker closes one: for 30 frames");

                RuleSet set;
                T.Equal(RuleReason.None, draft.Build(ref tables, out set), "build");
                T.Equal(1, set.Count, "one reactor");
                const string readBack = "WHEN input Hit IF FireSword > 0 AND Health < 20% of MaxHealth THEN Xyz for 30 frames";
                T.Equal(readBack, Text(ref set.On), "the read-back, written by code");

                ReactorDef typed;
                T.Check(Parse(readBack, out typed).Ok && RuleForm.Same(ref typed, ref set.On), "the text parses back to the same bytes");
                T.Check(Parse("WHEN  input Hit  IF Health < 1/5 of MaxHealth AND FireSword >= 1 THEN Xyz for 30 frames", out typed).Ok
                        && RuleForm.Hash(ref typed) == set.Hash, "another order and other spellings: the same rule, the same hash");

                RuleDraft again = default;
                again.Then(Rig.VXyz, frames: 30);
                again.IfValue(Weapon, Cmp.Ge, 1);
                again.IfRatio(MiniSv.Health, Cmp.Lt, 2, 10, MiniSv.MaxHealth);
                again.When(EdgeKind.Input, Hit);
                RuleSet set2;
                T.Equal(RuleReason.None, again.Build(ref tables, out set2), "build again");
                T.Equal(set.Hash, set2.Hash, "said another way, it has the same identity");

                T.Equal(1, RuleForm.ChainWith(rig.Bond.Reactors, ref set.On, ref tables, 4), "it feeds nothing and nothing feeds it");
                T.Equal(-1, RuleForm.Find(rig.Bond.Reactors, ref set.On), "not stored yet");
                ArmRule(rig, ref set.On);
                T.Check(RuleForm.Find(rig.Bond.Reactors, ref set2.On) >= 0, "'you already have this rule' is a lookup");
                rig.SayTo(Rig.Designer, Rig.VRage, 10);
                rig.Frame();
                foreach (uint unit in new uint[] { 10, 12 })
                {
                    rig.SayTo(Rig.Script, Rig.VHit, unit, amount: 85);
                    rig.InputEdges.Add(new Edge(EdgeKind.Input, Hit, unit));
                }
                rig.Frames(2);
                T.Equal(1, rig.Lane(10, MiniSv.CanXyz), "unit 10: hit, at 15%, holds the weapon");
                T.Equal(0, rig.Lane(12, MiniSv.CanXyz), "unit 12: no weapon");

                RuleDraft bad = default;
                RuleSet none;
                T.Equal(RuleReason.NoTrigger, bad.Build(ref tables, out none), "no when");
                bad.When(EdgeKind.Input, 1);
                T.Equal(RuleReason.NoEffect, bad.Build(ref tables, out none), "no then");
                T.Equal(RuleReason.TwoTriggers, bad.When(EdgeKind.Input, 2), "a second trigger is a second rule");
                T.Equal(RuleReason.None, bad.When(EdgeKind.Input, 1), "the same trigger again is fine");
                T.Equal(RuleReason.BadTrigger, bad.When(EdgeKind.None, 0), "not a trigger");
                bad.Then(Rig.VSpeed, 99999);
                T.Equal(RuleReason.BadAmount, bad.Build(ref tables, out none), "an amount outside the verb's limits");
                bad.UndoLast(); bad.Then(Rig.VUndo);
                T.Equal(RuleReason.BadEffect, bad.Build(ref tables, out none), "a verb no rule may use");
                bad.UndoLast(); bad.Then(Rig.VNuke, 5);
                T.Equal(RuleReason.BadEffect, bad.Build(ref tables, out none), "a verb the rule issuer class may not say");
                bad.UndoLast(); bad.Then(999);
                T.Equal(RuleReason.BadEffect, bad.Build(ref tables, out none), "no such verb");
                bad.UndoLast(); bad.Then(Rig.VXyz, frames: 301);
                T.Equal(RuleReason.BadDuration, bad.Build(ref tables, out none), "longer than the verb allows");
                bad.UndoLast(); bad.Then(Rig.VHit, 5, frames: 5);
                T.Equal(RuleReason.BadDuration, bad.Build(ref tables, out none), "a hit has no duration");
                bad.UndoLast(); bad.Then(Rig.VXyz);
                T.Equal(RuleReason.None, bad.Build(ref tables, out none), "after 'no, not that' it builds");
                bad.IfValue(MiniSv.Health, Cmp.Lt, 5); bad.IfValue(MiniSv.Health, Cmp.Gt, 7);
                T.Equal(RuleReason.NeverTrue, bad.Build(ref tables, out none), "below 5 and above 7: it could never fire");
                bad.UndoLast();
                T.Equal(RuleReason.None, bad.IfValue(MiniSv.Health, Cmp.Lt, 5), "a clause said twice counts once");
                bad.IfLevel(1); bad.IfLevel(2); bad.IfLevel(3);
                T.Equal(RuleReason.TooManyConditions, bad.IfLevel(0), "a fifth condition");
                for (int i = 0; i < 3; i++) bad.Then(Rig.VXyz);
                T.Equal(RuleReason.TooManyEffects, bad.Then(Rig.VXyz), "a fifth effect");
                for (int i = 0; i < 20; i++) bad.UndoLast();
                T.Equal(RuleReason.NothingToUndo, bad.UndoLast(), "nothing left to take back");
                T.Equal(RuleOpen.Trigger | RuleOpen.Effect | RuleOpen.Who, bad.Open(ref tables), "and the draft is empty again");
            }

            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.FillCauses();
                BondTables tables = rig.Tables;
                RuleDraft draft = default;
                draft.When(EdgeKind.EventEnter, MiniSv.EvLowHealth);
                draft.Then(Rig.VInvisible);
                draft.HoldAs(Hold.While);
                RuleSet set;
                T.Equal(RuleReason.None, draft.Build(ref tables, out set), "build a while rule");
                T.Equal(1, set.Count, "one reactor");
                T.Equal("WHEN event LowHealth starts THEN Invisible HELD", Text(ref set.On), "the held rule");
                ArmRule(rig, ref set.On);
                rig.Frame();
                rig.SayTo(Rig.Script, Rig.VHit, 20, amount: 75);
                rig.Frames(2);
                T.Equal(1, rig.Lane(20, MiniSv.Invisible), "invisible while low");
                rig.Frames(30);
                T.Equal(1, rig.Lane(20, MiniSv.Invisible), "for as long as it stays low");
                rig.SayTo(Rig.Script, Rig.VHeal, 20, amount: 30);
                rig.Frames(2);
                T.Equal(0, rig.Lane(20, MiniSv.Invisible), "visible again when it ends");
                T.Equal(0L, rig.Bond.Stats.Suppressed, "nothing was cut");

                RuleDraft bad = default;
                RuleSet none;
                bad.When(EdgeKind.Input, 1); bad.Then(Rig.VInvisible); bad.HoldAs(Hold.While);
                T.Equal(RuleReason.HoldNeedsAnEnd, bad.Build(ref tables, out none), "a key press has no end");
                bad.Clear(); bad.When(EdgeKind.EventEnter, 0); bad.Then(Rig.VXyz); bad.HoldAs(Hold.While);
                T.Equal(RuleReason.None, bad.Build(ref tables, out none), "an owned grant needs no revoke verb");
                bad.Clear(); bad.When(EdgeKind.EventEnter, 0); bad.Then(Rig.VHit, 5); bad.HoldAs(Hold.While);
                T.Equal(RuleReason.HoldNeedsAGrant, bad.Build(ref tables, out none), "a hit cannot be held");
                bad.Clear(); bad.When(EdgeKind.EventEnter, 0); bad.Then(Rig.VHit, 5); bad.HoldAs(Hold.Frames, 10);
                T.Equal(RuleReason.BadDuration, bad.Build(ref tables, out none), "nothing in it can last 10 frames");
                bad.Clear(); bad.When(EdgeKind.Input, 1); bad.Then(Rig.VXyz, frames: 12); bad.Then(Rig.VRage); bad.Then(Rig.VHeal, 5); bad.HoldAs(Hold.Frames, 30);
                T.Equal(RuleReason.None, bad.Build(ref tables, out none), "for 30 frames, with one effect that has its own duration");
                T.Equal("WHEN input Jump THEN Xyz for 12 frames AND Rage for 30 frames AND Heal 5", Text(ref none.On), "a said duration stays; an instant effect gets none");
                bad.Clear(); bad.When(EdgeKind.EventEnter, 0); bad.Then(Rig.VXyz); bad.HoldAs(Hold.Once);
                T.Equal(RuleReason.None, bad.Build(ref tables, out none), "once");
                T.Equal("WHEN event LowHealth starts THEN Xyz ONCE", Text(ref none.On), "once, read back");

                bad.Clear(); bad.When(EdgeKind.EventEnter, MiniSv.EvLowHealth); bad.For(ClassKind.Holds, 2); bad.Then(Rig.VInvisible); bad.HoldAs(Hold.While);
                T.Equal(RuleReason.None, bad.Build(ref tables, out none), "while, for holders");
                T.Equal(ClassKind.Holds, none.On.Class, "only a holder is granted");

            }

            using (Rig rig = new Rig(128, BondConfig.Default))
            {
                rig.FillCauses();
                BondTables tables = rig.Tables;
                tables.Verbs[Rig.VInvisible].DefaultFrames = 60;
                RuleDraft draft = default;
                draft.When(EdgeKind.EventEnter, MiniSv.EvLowHealth);
                draft.Then(Rig.VInvisible);
                draft.HoldAs(Hold.While);
                RuleSet set;
                T.Equal(RuleReason.None, draft.Build(ref tables, out set), "build a while rule on a verb with a default duration");
                T.Equal(ReactorFlags.Held, set.On.Flags, "its grant is held");
                ArmRule(rig, ref set.On);
                rig.Frame();
                rig.SayTo(Rig.Script, Rig.VHit, 20, amount: 75);
                rig.Frames(2);
                T.Equal(1, rig.Lane(20, MiniSv.Invisible), "invisible while low");
                rig.Frames(90);
                T.Equal(1, rig.Lane(20, MiniSv.Invisible), "past the verb's 60 frames, for as long as it stays low");
                rig.SayTo(Rig.Script, Rig.VHeal, 20, amount: 30);
                rig.Frames(2);
                T.Equal(0, rig.Lane(20, MiniSv.Invisible), "visible again when it ends");
            }
        }

        struct BoxReader : IStateReader
        {
            public int A, B, Ev;
            public int Read(uint slot, ushort lane) { return lane == 0 ? A : lane == 1 ? B : 0; }
            public bool Level(uint slot, ushort eventId) { return ((Ev >> eventId) & 1) != 0; }
            public int TemplateOf(uint slot) { return 1; }
        }

        public static void Canonical_form_matches_brute_force()
        {
            T.Begin("canonical form");
            Rng rng = new Rng(77);
            int never = 0, merged = 0, complete = 0;
            for (int round = 0; round < 12000; round++)
            {
                ReactorDef d = RandomDef(ref rng, small: true, dirty: true);
                ReactorDef c = d;
                RuleReason why = RuleForm.Canonical(ref c);
                bool ratio = false;
                Cond* conds = &d.C0;
                for (int i = 0; i < d.CondCount; i++) if (conds[i].Form == CondForm.ValueRatio) ratio = true;

                bool any = false, same = true;
                BoxReader box = default;
                for (int a = -8; a <= 8; a++)
                for (int b = -8; b <= 8; b++)
                for (int ev = 0; ev < 4; ev++)
                {
                    box.A = a; box.B = b; box.Ev = ev;
                    bool before = Reactors.Matches(&d, 7, ref box);
                    any |= before;
                    if (why == RuleReason.None && before != Reactors.Matches(&c, 7, ref box)) same = false;
                }

                if (why == RuleReason.NeverTrue) { never++; T.Check(!any, "NeverTrue, but a state fires it"); continue; }
                T.Equal(RuleReason.None, why, "a well-formed definition has a canonical form");
                T.Check(same, "the canonical form fires in other states");
                if (c.CondCount < d.CondCount) merged++;
                if (!ratio && d.Class == ClassKind.Any) { complete++; T.Check(any, "no state fires it, but the contradiction was not found"); }

                ReactorDef twice = c;
                T.Check(RuleForm.Canonical(ref twice) == RuleReason.None && RuleForm.Same(ref twice, ref c), "canonical of canonical is itself");

                ReactorDef shuffled = d;
                Cond* sc = &shuffled.C0;
                for (int i = shuffled.CondCount - 1; i > 0; i--) { int j = rng.Below(i + 1); Cond t = sc[i]; sc[i] = sc[j]; sc[j] = t; }
                T.Check(RuleForm.Canonical(ref shuffled) == RuleReason.None && RuleForm.Same(ref shuffled, ref c), "the order of the conditions does not matter");
            }
            T.Check(never > 500 && merged > 500 && complete > 500, "coverage: " + never + " contradictions, " + merged + " merged, " + complete + " complete");

            ReactorDef e = default;
            e.Edge = EdgeKind.Input; e.EffectCount = 1; e.E0 = new Effect(Rig.VXyz);
            e.CondCount = 1; e.C0 = Cond.Value(0, Cmp.Le, int.MaxValue);
            T.Check(RuleForm.Canonical(ref e) == RuleReason.None && e.CondCount == 0, "'at most the largest number' says nothing");
            e.CondCount = 1; e.C0 = Cond.Value(0, Cmp.Lt, int.MinValue);
            T.Equal(RuleReason.NeverTrue, RuleForm.Canonical(ref e), "'below the smallest number' is never true");
            e.CondCount = 1; e.C0 = Cond.Value(0, Cmp.Ne, int.MinValue);
            T.Check(RuleForm.Canonical(ref e) == RuleReason.None && e.C0.Op == Cmp.Gt && e.C0.Num == int.MinValue, "'not the smallest' is 'above the smallest'");
            e.CondCount = 2; e.C0 = Cond.Value(0, Cmp.Ge, 5); e.C1 = Cond.Value(0, Cmp.Le, 5);
            T.Check(RuleForm.Canonical(ref e) == RuleReason.None && e.CondCount == 1 && e.C0.Op == Cmp.Eq && e.C0.Num == 5, "'at least 5 and at most 5' is 'equal to 5'");
            e.CondCount = 1; e.C0 = Cond.Ratio(0, Cmp.Lt, int.MinValue, int.MaxValue, 1);
            T.Equal(RuleReason.None, RuleForm.Canonical(ref e), "the largest factors do not overflow");
            e.CondCount = 0; e.EffectCount = 0;
            T.Equal(RuleReason.Malformed, RuleForm.Canonical(ref e), "no effect: malformed");
        }

        public static void Rule_text_round_trips()
        {
            T.Begin("rule text");
            Rng rng = new Rng(4242);
            ToyNames names = default;
            byte[] buffer = new byte[2048];
            byte[] damaged = new byte[2100];
            int never = 0, quoted = 0, stable = 0, refused = 0;
            for (int round = 0; round < 30000; round++)
            {
                ReactorDef d = RandomDef(ref rng, small: false, dirty: true);
                TextResult w = RuleText.Write(ref d, buffer, ref names);
                T.Check(w.Ok, "every well-formed definition can be written: " + w.Error);
                ReadOnlySpan<byte> text = new ReadOnlySpan<byte>(buffer, 0, w.Position);
                if (text.IndexOf((byte)'"') >= 0) quoted++;

                ReactorDef c = d;
                RuleReason why = RuleForm.Canonical(ref c);
                ReactorDef parsed;
                TextResult p = RuleText.Parse(text, ref names, out parsed);
                if (why == RuleReason.NeverTrue) { never++; T.Equal(TextError.NeverTrue, p.Error, "a contradiction is reported by the parser too"); continue; }
                T.Check(p.Ok && RuleForm.Same(ref parsed, ref c), "Parse(Write(d)) != Canonical(d): " + p.Error + " at " + p.Position + " in " + Encoding.UTF8.GetString(text));

                if (round % 50 == 0)
                {
                    int cut = rng.Below(w.Position);
                    buffer[cut + 0 < buffer.Length ? cut : 0] = 0xEE;
                    byte[] small = new byte[cut + 8];
                    for (int i = 0; i < small.Length; i++) small[i] = 0xEE;
                    TextResult s = RuleText.Write(ref d, new Span<byte>(small, 0, cut), ref names);
                    T.Equal(TextError.NoRoom, s.Error, "no room");
                    bool clean = true;
                    for (int i = cut; i < small.Length; i++) if (small[i] != 0xEE) clean = false;
                    T.Check(clean, "it wrote past the end");
                    w = RuleText.Write(ref d, buffer, ref names);
                    text = new ReadOnlySpan<byte>(buffer, 0, w.Position);
                }

                text.CopyTo(damaged);
                int n = text.Length;
                int at = rng.Below(n);
                switch (rng.Below(3))
                {
                    case 0: damaged[at] = (byte)rng.Below(256); break;
                    case 1: Array.Copy(damaged, at + 1, damaged, at, n - at - 1); n--; break;
                    default: Array.Copy(damaged, at, damaged, at + 1, n - at); damaged[at] = (byte)" \"%/-9A<"[rng.Below(8)]; n++; break;
                }
                ReactorDef odd;
                TextResult q = RuleText.Parse(new ReadOnlySpan<byte>(damaged, 0, n), ref names, out odd);
                if (!q.Ok) { refused++; continue; }
                stable++;
                TextResult w2 = RuleText.Write(ref odd, buffer, ref names);
                ReactorDef back;
                T.Check(w2.Ok && RuleText.Parse(new ReadOnlySpan<byte>(buffer, 0, w2.Position), ref names, out back).Ok && RuleForm.Same(ref back, ref odd),
                        "an accepted text is not stable");
            }
            T.Check(never > 100 && quoted > 1000 && stable > 1000 && refused > 5000,
                    "coverage: " + never + " contradictions, " + quoted + " with quoted names, " + stable + " damaged but valid, " + refused + " refused");

            ReactorDef d1;
            T.Check(Parse("WHEN input \"AND\" ON template \"Boss Monster\" IF not in Raging THEN Speed -200 for 60 frames to other ONCE", out d1).Ok, "quoted names parse");
            T.Equal("WHEN input \"AND\" ON template \"Boss Monster\" IF not in Raging THEN Speed -200 for 60 frames to other ONCE", Text(ref d1), "and are written with quotes again");
            T.Check(Parse("WHEN input Épée ON unit 4000000000 THEN Arm with 3", out d1).Ok && d1.ClassArg == 4000000000u && d1.E0.Arg0 == 3, "non-ASCII names, large unit numbers, arguments");
            T.Check(Parse("WHEN area \"in\" left ON holders of FireSword IF Health >= 3/7 of MaxHealth THEN Heal 5", out d1).Ok && d1.C0.Num == 3 && d1.C0.Den == 7, "a fraction that is not a percent");
            T.Equal("WHEN area \"in\" left ON holders of FireSword IF Health >= 3/7 of MaxHealth THEN Heal 5", Text(ref d1), "is written as a fraction");
            T.Check(Parse("WHEN touch Spikes starts ON holders of FireSword THEN Hit 5", out d1).Ok && d1.Edge == EdgeKind.ContactEnter && d1.EdgeId == 1, "a touch start parses");
            T.Equal("WHEN touch Spikes starts ON holders of FireSword THEN Hit 5", Text(ref d1), "and is written the same way");
            T.Check(Parse("WHEN touch \"starts\" ends THEN Heal 1", out d1).Ok && d1.Edge == EdgeKind.ContactLeave && d1.EdgeId == 2, "a touch named like a grammar word is quoted");
            T.Check(Parse("WHEN trigger \"Goal Line\" entered THEN Heal 1", out d1).Ok && d1.Edge == EdgeKind.TriggerEnter && d1.EdgeId == 1, "a trigger enter parses");
            T.Check(Parse("WHEN trigger Lava left THEN Heal 1", out d1).Ok && d1.Edge == EdgeKind.TriggerLeave && d1.EdgeId == 0, "a trigger leave parses");
            T.Equal("WHEN trigger Lava left THEN Heal 1", Text(ref d1), "and is written the same way");
            T.Equal(TextError.Expected, Parse("WHEN touch Ground entered THEN Heal 1", out d1).Error, "a touch starts or ends; it is not entered");
            T.Equal(TextError.Expected, Parse("WHEN trigger Lava starts THEN Heal 1", out d1).Error, "a trigger is entered or left; it does not start");
            T.Equal(TextError.UnknownName, Parse("WHEN trigger Arena entered THEN Heal 1", out d1).Error, "trigger names are their own list, apart from areas");
            T.Equal(TextError.UnknownName, Parse("WHEN input Nope THEN Xyz", out d1).Error, "a name the pack does not have");
            T.Equal(TextError.Expected, Parse("WHEN input Hit THEN", out d1).Error, "the effect is missing");
            T.Equal(TextError.Expected, Parse("WHEN input Hit IF Health < 20% THEN Xyz", out d1).Error, "20% of what?");
            T.Equal(TextError.Expected, Parse("input Hit THEN Xyz", out d1).Error, "it must start with WHEN");
            T.Equal(TextError.Expected, Parse("WHEN input AND THEN Xyz", out d1).Error, "a grammar word is not a name unless quoted");
            T.Equal(TextError.Trailing, Parse("WHEN input Hit THEN Xyz and more", out d1).Error, "text after the end");
            T.Equal(TextError.BadNumber, Parse("WHEN input Hit IF Health < 99999999999 THEN Xyz", out d1).Error, "a number that does not fit");
            T.Equal(TextError.BadNumber, Parse("WHEN input Hit IF Health < 1/0 of MaxHealth THEN Xyz", out d1).Error, "a fraction over zero");
            T.Equal(TextError.TooMany, Parse("WHEN input Hit THEN Xyz AND Xyz AND Xyz AND Xyz AND Xyz", out d1).Error, "five effects");
            T.Equal(TextError.NeverTrue, Parse("WHEN input Hit IF Health < 5 AND Health > 7 THEN Xyz", out d1).Error, "it parses, but it could never fire");
            T.Equal(TextError.Expected, Parse("", out d1).Error, "empty text");
            T.Check(Parse("WHEN input Hit THEN Aura \"Shield Up\" for 9 frames to other AND Heal", out d1).Ok && d1.E0.Amount == 1 && d1.E0.Frames == 9 && d1.E0.To == EffectTo.Other, "a verb that takes a clip takes its name");
            T.Equal("WHEN input Hit THEN Aura \"Shield Up\" for 9 frames to other AND Heal", Text(ref d1), "and is written with the name");
            T.Check(Parse("WHEN input Hit THEN Aura 1 for 9 frames to other AND Heal", out ReactorDef numbered).Ok && RuleForm.Same(ref numbered, ref d1), "the number still works and is the same rule");
            T.Check(Parse("WHEN clip \"Shield Up\" starts THEN Aura \"HELD\" HELD", out d1).Ok && d1.E0.Amount == 2 && (d1.Flags & ReactorFlags.Held) != 0, "a quoted clip name, then the grammar word");
            T.Equal("WHEN clip \"Shield Up\" starts THEN Aura \"HELD\" HELD", Text(ref d1), "both are written back");
            T.Check(Parse("WHEN input Hit THEN Aura 77", out d1).Ok, "a clip number without a name parses");
            T.Equal("WHEN input Hit THEN Aura 77", Text(ref d1), "and stays a number");
            T.Equal(TextError.UnknownName, Parse("WHEN input Hit THEN Aura Nope", out d1).Error, "a clip the names do not have");
            T.Equal(25, Parse("WHEN input Hit THEN Aura Nope", out d1).Position, "the error points at the clip name");
            T.Equal(TextError.Trailing, Parse("WHEN input Hit THEN Heal Nope", out d1).Error, "other verbs take no clip name");
            T.Equal(25, Parse("WHEN input Hit IF Health << 5 THEN Xyz", out d1).Position, "the error says where: byte 25 is the bad operator");
        }

        public static void Value_edges_read_and_write()
        {
            T.Begin("value edges in text and words");
            T.Check(Parse("WHEN value Health drops THEN Heal 5", out ReactorDef drop).Ok, "a value that drops is a trigger");
            T.Equal(EdgeKind.ValueDrop, drop.Edge, "drops is ValueDrop");
            T.Equal((ushort)0, drop.EdgeId, "on the Health lane");
            T.Equal("WHEN value Health drops THEN Heal 5", Text(ref drop), "it reads back the same");
            T.Check(Parse("WHEN value Aura rises ON template Archer THEN Heal 5", out ReactorDef rise).Ok, "a value that rises is a trigger");
            T.Equal(EdgeKind.ValueRise, rise.Edge, "rises is ValueRise");
            T.Equal(TextError.Expected, Parse("WHEN value Health falls THEN Heal 5", out _).Error, "only drops or rises");
            T.Check(!Parse("WHILE value Health drops THEN Heal 5", out _).Ok, "a value change is a moment, so it cannot be held");
            ToyNames names = default;
            T.Check(RuleWords.Write(ref drop, ref names, out string words).Ok, "it can be said in words");
            T.Equal("When Health drops, then Heal 5.", words, "in words it is the value's name and the change");
            T.Check(RuleWords.Parse(words, ref names, out ReactorDef back).Ok && RuleForm.Same(ref back, ref drop), "and the words parse back to the rule");
        }

        public static void Rule_words_round_trip()
        {
            T.Begin("rule words");
            Rng rng = new Rng(777);
            ToyNames names = default;
            int never = 0, quoted = 0, stable = 0, refused = 0;
            for (int round = 0; round < 30000; round++)
            {
                ReactorDef d = RandomDef(ref rng, small: false, dirty: true);
                TextResult w = RuleWords.Write(ref d, ref names, out string words);
                T.Check(w.Ok && words != null, "every well-formed definition can be said in words: " + w.Error);
                if (words.IndexOf('"') >= 0) quoted++;

                ReactorDef c = d;
                RuleReason why = RuleForm.Canonical(ref c);
                TextResult p = RuleWords.Parse(words, ref names, out ReactorDef parsed);
                if (why == RuleReason.NeverTrue) { never++; T.Equal(TextError.NeverTrue, p.Error, "a contradiction is reported in words too"); continue; }
                T.Check(p.Ok && RuleForm.Same(ref parsed, ref c), "Parse(Write(d)) != Canonical(d): " + p.Error + " at " + p.Position + " in " + words);

                string exact = Text(ref c);
                T.Check(RuleWords.ToExact(words, out string back).Ok, "words into exact text");
                T.Check(Parse(back, out ReactorDef viaExact).Ok && RuleForm.Same(ref viaExact, ref c), "the exact text of the words is the rule");
                RuleWords.Write(ref c, ref names, out string again);
                T.Equal(again, RuleWords.FromExact(exact), "words from the definition and from its exact text agree");

                char[] chars = words.ToCharArray();
                int at = rng.Below(chars.Length);
                string odd = rng.Below(2) == 0
                    ? words.Remove(at, 1)
                    : words.Insert(at, " ,.\"%9aT".Substring(rng.Below(8), 1));
                TextResult q = RuleWords.Parse(odd, ref names, out ReactorDef oddDef);
                if (!q.Ok) { refused++; T.Check(q.Position >= 0 && q.Position <= odd.Length, "the error points inside the words"); continue; }
                stable++;
                RuleWords.Write(ref oddDef, ref names, out string oddWords);
                T.Check(RuleWords.Parse(oddWords, ref names, out ReactorDef oddBack).Ok && RuleForm.Same(ref oddBack, ref oddDef), "accepted words are not stable");
            }
            T.Check(never > 100 && quoted > 1000 && stable > 1000 && refused > 5000,
                    "coverage: " + never + " contradictions, " + quoted + " with quoted names, " + stable + " damaged but valid, " + refused + " refused");

            const string sentence = "When Hit is pressed, for holders of FireSword, if Health is below 20% of MaxHealth and it is not in Raging, then Xyz for 30 frames, only once.";
            T.Check(Parse("WHEN input Hit ON holders of FireSword IF Health < 20% of MaxHealth AND not in Raging THEN Xyz for 30 frames ONCE", out ReactorDef d1).Ok, "parse");
            RuleWords.Write(ref d1, ref names, out string said);
            T.Equal(sentence, said, "the README example in words");
            T.Check(RuleWords.Parse("when Hit IS PRESSED for holders of FireSword if Health is below 20% of MaxHealth and it is not in Raging then Xyz for 30 frames only once", ref names, out ReactorDef loose).Ok
                    && RuleForm.Same(ref loose, ref d1), "keywords in any case (names keep theirs), commas and the full stop optional");
            T.Equal("When the LowHealth event ends, for every \"Boss Monster\", if MoveSpeed is not 5 and Health is at least 3/7 of MaxHealth, then Speed -200 to the other unit with 3 and Heal.",
                    FromText("WHEN event LowHealth ends ON template \"Boss Monster\" IF Health >= 3/7 of MaxHealth AND MoveSpeed != 5 THEN Speed -200 to other with 3 AND Heal"), "events, templates, fractions, other, with; conditions in canonical order");
            T.Equal("When a unit leaves \"in\", for unit 7, if Health is exactly 0 and it is in Raging, then Undo.",
                    FromText("WHEN area \"in\" left ON unit 7 IF in Raging AND Health = 0 THEN Undo"), "areas, units, levels, and a verb named like nothing in particular");
            T.Equal("When \"AND\" is pressed, then Rage.", FromText("WHEN input \"AND\" THEN Rage"), "a grammar word stays quoted");
            T.Equal("When the \"Shield Up\" clip starts, then Heal 5.", FromText("WHEN clip \"Shield Up\" starts THEN Heal 5"), "clips");
            T.Equal("When the Spikes touch starts, for holders of FireSword, then Hit 5.", FromText("WHEN touch Spikes starts ON holders of FireSword THEN Hit 5"), "touches");
            T.Equal("When a unit enters trigger \"Goal Line\", then Heal 1.", FromText("WHEN trigger \"Goal Line\" entered THEN Heal 1"), "triggers");
            T.Equal("When a unit leaves trigger Lava, then Heal 1.", FromText("WHEN trigger Lava left THEN Heal 1"), "leaving a trigger");
            T.Equal("When Hit is pressed, then Aura \"Shield Up\" for 9 frames to the other unit and Heal, only once.",
                    FromText("WHEN input Hit THEN Aura \"Shield Up\" for 9 frames to other AND Heal ONCE"), "a clip name after the verb");
            T.Equal("When the \"Shield Up\" clip starts, then Aura \"HELD\", until the trigger ends.", FromText("WHEN clip \"Shield Up\" starts THEN Aura \"HELD\" HELD"), "a clip name, held");
            T.Check(RuleWords.Parse("when the \"Shield Up\" clip starts then Aura \"HELD\" until the trigger ends", ref names, out ReactorDef heldClip).Ok
                    && heldClip.E0.Amount == 2 && (heldClip.Flags & ReactorFlags.Held) != 0, "a clip name is read from words");
            T.Check(RuleWords.Parse("when the \"Shield Up\" clip starts then Aura until the trigger ends", ref names, out heldClip).Ok
                    && heldClip.E0.Amount == 0 && (heldClip.Flags & ReactorFlags.Held) != 0, "until is not read as a clip name");
            T.Equal(TextError.UnknownName, RuleWords.Parse("When Nope is pressed, then Xyz.", ref names, out _).Error, "a name the pack does not have");
            T.Equal(5, RuleWords.Parse("When Nope is pressed, then Xyz.", ref names, out _).Position, "the error points at the word");
            T.Equal(TextError.Expected, RuleWords.Parse("When Hit is pressed, if Health is under 5, then Xyz.", ref names, out _).Error, "an operator the wording does not have");
            T.Equal(TextError.Expected, RuleWords.Parse("When Hit is pressed, Xyz.", ref names, out _).Error, "then is needed");
            T.Equal(TextError.Trailing, RuleWords.Parse("When Hit is pressed, then Xyz. And more", ref names, out _).Error, "words after the end");
            T.Equal(TextError.BadName, RuleWords.Parse("When \"Hit is pressed, then Xyz.", ref names, out _).Error, "an open quote");
            QuotedPunctuation();
        }

        struct PunctuationNames : IRuleNames
        {
            public const uint First = 256;
            public static readonly string[] Clips = { ",", ".", "Retreat", "Shield Space", "a,b", "a.b", "AND", "12", "名前,章" };
            ToyNames pack;

            public int NameOf(NameKind kind, uint id, Span<byte> destination)
            {
                if (kind != NameKind.Clip || id < First || id - First >= (uint)Clips.Length)
                    return pack.NameOf(kind, id, destination);
                string name = Clips[id - First];
                int length = Encoding.UTF8.GetByteCount(name);
                return length <= destination.Length ? Encoding.UTF8.GetBytes(name.AsSpan(), destination) : -1;
            }

            public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
            {
                if (kind == NameKind.Clip)
                {
                    Span<byte> candidate = stackalloc byte[64];
                    for (uint i = 0; i < (uint)Clips.Length; i++)
                    {
                        int length = NameOf(kind, First + i, candidate);
                        if (length == name.Length && name.SequenceEqual(candidate.Slice(0, length)))
                        {
                            id = First + i;
                            return true;
                        }
                    }
                }
                return pack.Find(kind, name, out id);
            }

            public bool TakesClip(uint verb) => pack.TakesClip(verb);
        }

        static void QuotedPunctuation()
        {
            PunctuationNames names = default;
            for (int i = 0; i < PunctuationNames.Clips.Length; i++)
            {
                string quoted = "\"" + PunctuationNames.Clips[i] + "\"";
                foreach (var (text, trigger, effect) in new[]
                {
                    ("WHEN clip " + quoted + " starts THEN Heal 5", true, false),
                    ("WHEN input Hit THEN Aura " + quoted, false, true),
                    ("WHEN input Hit THEN Aura " + quoted + " for 9 frames to other", false, true),
                    ("WHEN input Hit THEN Aura " + quoted + " with 7", false, true),
                    ("WHEN clip " + quoted + " ends THEN Aura " + quoted, true, true),
                    ("WHEN input Hit THEN Aura " + quoted + " AND Heal 5 ONCE", false, true),
                    ("WHEN clip " + quoted + " starts THEN Aura " + quoted + " HELD", true, true),
                })
                {
                    var exact = RuleText.Parse(Encoding.UTF8.GetBytes(text), ref names, out ReactorDef wanted);
                    T.Check(exact.Ok, "exact input: " + text);
                    T.Check((!trigger || wanted.EdgeId == PunctuationNames.First + i) &&
                        (!effect || wanted.E0.Amount == PunctuationNames.First + i), "exact named binding: " + text);
                    var wrote = RuleWords.Write(ref wanted, ref names, out string words);
                    T.Check(wrote.Ok && words != null && words.EndsWith("."), "write words: " + text);
                    if (!wrote.Ok || words == null) continue;
                    foreach (string sentence in new[] { words, words.Substring(0, words.Length - 1) })
                    {
                        var converted = RuleWords.ToExact(sentence, out string canonical);
                        T.Check(converted.Ok, "quoted name to exact: " + sentence);
                        T.Check(converted.Ok && RuleText.Parse(Encoding.UTF8.GetBytes(canonical), ref names, out ReactorDef viaExact).Ok &&
                            RuleForm.Same(ref wanted, ref viaExact), "exact definition preserved: " + sentence);
                        var parsed = RuleWords.Parse(sentence, ref names, out ReactorDef actual);
                        T.Check(parsed.Ok && RuleForm.Same(ref wanted, ref actual),
                            "words definition preserved: " + sentence + " " + parsed.Error + " edge " + actual.EdgeId + " amount " + actual.E0.Amount);
                    }
                }
            }

            var absent = RuleWords.Parse("When Hit is pressed, then Aura.", ref names, out ReactorDef noClip);
            T.Check(absent.Ok && noClip.E0.Amount == 0, "an actual missing clip argument remains missing");
            foreach (var (sentence, pass) in new[]
            {
                ("When Hit is pressed, then Heal 5.", true),
                ("When Hit is pressed then Heal 5", true),
                ("When Hit is pressed \",\" then Heal 5.", false),
                ("When Hit is pressed, then Heal 5 \".\"", false),
                ("When the Retreat clip starts, then Aura, only once, until the trigger ends.", true),
                ("When the Retreat clip starts, then Aura, only once \",\" until the trigger ends.", false),
            })
            {
                T.Equal(pass, RuleWords.ToExact(sentence, out _).Ok, "structural punctuation: " + sentence);
                T.Equal(pass, RuleWords.Parse(sentence, ref names, out _).Ok, "structural parse: " + sentence);
            }
        }

        struct MaxReadBackNames : IRuleNames
        {
            public int NameOf(NameKind kind, uint id, Span<byte> destination)
            {
                destination.Fill((byte)('a' + (int)kind));
                destination[0] = 0xC3;
                destination[1] = 0xA9;
                destination[2] = (byte)('A' + id);
                return destination.Length;
            }

            public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
            {
                id = name.Length < 3 ? uint.MaxValue : (uint)(name[2] - 'A');
                return id < 16;
            }

            public bool TakesClip(uint verb) { return false; }
        }

        public static void Rule_words_bounds_and_failure_allocation()
        {
            T.Begin("rule words scratch");
            MaxReadBackNames names = default;
            ReactorDef crowded = new ReactorDef { Edge = EdgeKind.ClipStart, EdgeId = 11, Class = ClassKind.Holds, ClassArg = 9, CondCount = 4, EffectCount = 4 };
            Cond* cond = &crowded.C0;
            Effect* effect = &crowded.E0;
            for (ushort i = 0; i < 4; i++)
            {
                cond[i] = Cond.Ratio(i, Cmp.Le, 13 + i, 7, (ushort)(i + 4));
                effect[i] = new Effect(i, int.MinValue + i, int.MaxValue - i, EffectTo.Other, uint.MaxValue - i);
            }

            Span<byte> exact = stackalloc byte[4096];
            TextResult canonical = RuleText.Write(ref crowded, exact, ref names);
            TextResult display = RuleWords.Write(ref crowded, ref names, out string words);
            T.Check(canonical.Ok && canonical.Position > 3500, "bounded read-back exercises nearly all of the scratch");
            T.Equal(canonical.Error, display.Error, "the same status");
            T.Equal(canonical.Position, display.Position, "the same exact UTF-8 length");
            T.Equal(RuleWords.FromExact(Encoding.UTF8.GetString(exact.Slice(0, canonical.Position))), words, "long UTF-8 names are unchanged");
            T.Equal("When \"pressed\" is pressed, then \"EXACTLY\".", RuleWords.FromExact("WHEN input pressed THEN EXACTLY"), "maximum-length keywords still need quotes");

            ReactorDef malformed = default;
            for (int i = 0; i < 100; i++) RuleWords.Write(ref malformed, ref names, out _);
            long before = GC.GetAllocatedBytesForCurrentThread();
            TextResult invalid = RuleWords.Write(ref malformed, ref names, out string missing);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            T.Equal(TextError.Malformed, invalid.Error, "empty definition refused");
            T.Equal(0, invalid.Position, "empty definition starts at zero");
            T.Check(missing == null, "no words on failure");
            T.Equal(0L, allocated, "the malformed read-back allocates nothing");
            NamedClipReadBackBounds();
        }

        readonly struct ClipReadBackNames : IRuleNames
        {
            readonly int length;
            readonly bool backslash;

            public ClipReadBackNames(int length, bool backslash)
            {
                this.length = length;
                this.backslash = backslash;
            }

            public string Label(NameKind kind, uint id)
            {
                string prefix = $"Visuel é {kind} {id} " + (backslash ? "\\" : "");
                return prefix + new string('x', length - Encoding.UTF8.GetByteCount(prefix));
            }

            public int NameOf(NameKind kind, uint id, Span<byte> destination)
            {
                if (id >= 16 || destination.Length < length) return -1;
                return Encoding.UTF8.GetBytes(Label(kind, id).AsSpan(), destination);
            }

            public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
            {
                for (uint i = 0; i < 16; i++)
                {
                    if (name.SequenceEqual(Encoding.UTF8.GetBytes(Label(kind, i)))) { id = i; return true; }
                }
                id = 0;
                return false;
            }

            public bool TakesClip(uint verb) { return verb >= 1 && verb <= 4; }
        }

        static string QuotedClipReadBackName(ClipReadBackNames names, NameKind kind, uint id) =>
            "\"" + names.Label(kind, id) + "\"";

        static string NamedClipReadBackText(ClipReadBackNames names, int clipEffects, bool fullSyntax)
        {
            var text = new StringBuilder();
            if (fullSyntax)
                text.Append("WHEN trigger ").Append(QuotedClipReadBackName(names, NameKind.Trigger, 1))
                    .Append(" entered ON holders of ").Append(QuotedClipReadBackName(names, NameKind.Lane, 9));
            else
                text.Append("WHEN clip ").Append(QuotedClipReadBackName(names, NameKind.Clip, 1))
                    .Append(" starts ON template ").Append(QuotedClipReadBackName(names, NameKind.Template, 2));
            for (uint i = 0; i < 4; i++)
            {
                text.Append(i == 0 ? " IF " : " AND ").Append(QuotedClipReadBackName(names, NameKind.Lane, i + 1)).Append(" <= ");
                if (fullSyntax) text.Append("-2147483647/2147483646"); else text.Append(13 + i).Append("/7");
                text.Append(" of ").Append(QuotedClipReadBackName(names, NameKind.Lane, i + 5));
            }
            for (uint i = 0; i < 4; i++)
            {
                bool clip = i < clipEffects;
                text.Append(i == 0 ? " THEN " : " AND ")
                    .Append(QuotedClipReadBackName(names, NameKind.Verb, clip ? i + 1 : i + 5)).Append(' ');
                if (clip) text.Append(QuotedClipReadBackName(names, NameKind.Clip, i + 5)); else text.Append(25 + i);
                if (fullSyntax) text.Append(" for 2147483647 frames to other with 4294967295");
            }
            if (fullSyntax) text.Append(" ONCE HELD");
            return text.ToString();
        }

        static void NamedClipReadBackBounds()
        {
            foreach (var (labelBytes, clipEffects, backslash, fullSyntax) in new[]
            {
                (64, 4, false, false), (200, 4, false, false),
                (255, 0, false, false), (255, 1, false, false),
                (255, 2, false, false), (255, 4, false, false),
                (255, 4, true, false), (255, 4, true, true),
            })
            {
                ClipReadBackNames names = new ClipReadBackNames(labelBytes, backslash);
                string label = $"named clips: {labelBytes}B, clips={clipEffects}, backslash={backslash}, full syntax={fullSyntax}";
                var parsed = RuleText.Parse(Encoding.UTF8.GetBytes(NamedClipReadBackText(names, clipEffects, fullSyntax)), ref names, out ReactorDef wanted);
                T.Check(parsed.Ok && wanted.CondCount == 4 && wanted.EffectCount == 4, label + " exact rule parses");
                if (!parsed.Ok) continue;
                Span<byte> exact = new byte[5120];
                var wrote = RuleText.Write(ref wanted, exact, ref names);
                T.Check(wrote.Ok, label + " exact text fits the proven bound");
                if (!wrote.Ok) continue;
                if (labelBytes == 255 && clipEffects >= 2) T.Check(wrote.Position > 4096, label + " crosses the old bound");
                if (fullSyntax) T.Check(wrote.Position > 4900, label + " nearly full syntax");
                var exactParsed = RuleText.Parse(exact.Slice(0, wrote.Position), ref names, out ReactorDef viaExact);
                T.Check(exactParsed.Ok && RuleForm.Same(ref wanted, ref viaExact), label + " exact roundtrip");
                var fromExact = RuleWords.FromExact(Encoding.UTF8.GetString(exact.Slice(0, wrote.Position)));
                T.Check(fromExact != null, label + " exact-to-words");
                if (fromExact != null)
                {
                    var wordsParsed = RuleWords.Parse(fromExact, ref names, out ReactorDef viaWords);
                    T.Check(wordsParsed.Ok && RuleForm.Same(ref wanted, ref viaWords), label + " preconverted words roundtrip");
                    if (backslash) T.Check(fromExact.IndexOf('\\') >= 0, label + " backslash is a literal quoted name byte");
                }
                var display = RuleWords.Write(ref wanted, ref names, out string words);
                T.Check(display.Ok && words != null && words == fromExact, label + " read-back emits words");
                T.Equal(wrote.Position, display.Position, label + " same exact UTF-8 position");
                if (words != null)
                {
                    var actual = RuleWords.Parse(words, ref names, out ReactorDef back);
                    T.Check(actual.Ok && RuleForm.Same(ref wanted, ref back), label + " generated words roundtrip");
                }
            }
        }

        static string FromText(string exact)
        {
            T.Check(Parse(exact, out ReactorDef d).Ok, "parse " + exact);
            ToyNames names = default;
            RuleWords.Write(ref d, ref names, out string words);
            return words;
        }

        sealed class Witness
        {
            public RuleVars Vars;
            public long[] Values;
        }

        struct WitnessReader : IStateReader
        {
            public Witness W;
            public int Read(uint slot, ushort lane) { int v; return W.Vars.HasLane(lane, out v) ? (int)W.Values[v] : 0; }
            public bool Level(uint slot, ushort eventId) { int v; return W.Vars.HasEvent(eventId, out v) && W.Values[v] != 0; }
            public int TemplateOf(uint slot) { return W.Vars.TemplateVar >= 0 ? (int)W.Values[W.Vars.TemplateVar] : 0; }
        }

        static bool FiresIn(ref ReactorDef d, RuleVars vars, long[] values)
        {
            WitnessReader reader;
            reader.W = new Witness { Vars = vars, Values = values };
            uint slot = vars.UnitVar >= 0 ? (uint)values[vars.UnitVar] : 5u;
            fixed (ReactorDef* p = &d) return Reactors.Matches(p, slot, ref reader);
        }

        public static void Generated_cases_agree_with_the_matcher()
        {
            T.Begin("generated cases");
            Rng rng = new Rng(9);
            int cases = 0, idleSeen = 0, dead = 0, unknownSeen = 0, pairs = 0;
            for (int round = 0; round < 4000; round++)
            {
                ReactorDef d = RandomDef(ref rng, small: false, dirty: false);
                RuleVars vars = new RuleVars();
                Truth canFire; List<int> idle; int unknown;
                List<Scenario> list = RuleChecks.Scenarios(d, vars, out canFire, out idle, out unknown);
                unknownSeen += unknown;
                idleSeen += idle.Count;
                if (canFire == Truth.False) dead++;
                T.Check(canFire != Truth.True || (list.Count > 0 && list[0].Fires), "a rule that can fire has a firing case first");
                foreach (Scenario s in list)
                {
                    cases++;
                    T.Check(FiresIn(ref d, vars, s.Values) == s.Fires, "the matcher disagrees with a generated case (condition " + s.Condition + ") of " + Text(ref d));
                    if (s.Condition >= 0 && s.Fires) pairs++;
                }
            }
            T.Check(cases > 8000 && pairs > 3000 && idleSeen > 50 && dead > 50, "coverage: " + cases + " cases, " + pairs + " boundary pairs, " + idleSeen + " idle conditions, " + dead + " dead rules");
            Console.WriteLine("        " + cases.ToString("N0") + " generated cases replayed in the run-time matcher (" + pairs.ToString("N0") + " boundary pairs), "
                              + idleSeen + " conditions that never decide, " + dead + " dead rules, " + unknownSeen + " unknown");

            ReactorDef rule;
            T.Check(Parse("WHEN input Hit IF Health < 20% of MaxHealth AND FireSword > 0 THEN Xyz for 30 frames", out rule).Ok, "parse");
            RuleVars world = new RuleVars();
            world.LaneRange = lane => lane == MiniSv.Health ? (0, 100000) : lane == MiniSv.MaxHealth ? (1, 100000) : lane == MiniSv.Rage ? (0, 1000) : ((long, long)?)null;
            Truth can; List<int> never; int unsure;
            List<Scenario> three = RuleChecks.Scenarios(rule, world, out can, out never, out unsure);
            T.Equal(5, three.Count, "the plain case, and a pair on the boundary of each condition");
            T.Check(never.Count == 0 && unsure == 0, "both conditions decide");
            int health, max, sword;
            world.HasLane(MiniSv.Health, out health); world.HasLane(MiniSv.MaxHealth, out max); world.HasLane(MiniSv.Rage, out sword);
            foreach (Scenario s in three)
            {
                Console.WriteLine("        case: Health " + s.Values[health].ToString().PadLeft(6) + ", MaxHealth " + s.Values[max] + ", FireSword " + s.Values[sword].ToString().PadLeft(4)
                                  + (s.Fires ? "  -> fires" : "  -> does not fire"));
                T.Check((s.Values[health] * 5 < s.Values[max] && s.Values[sword] > 0) == s.Fires, "worked by hand");
            }
            T.Check(three[1].Condition == 0 && three[1].Fires && three[1].Values[sword] == 1, "one sword is enough");
            T.Check(three[2].Condition == 0 && !three[2].Fires && three[2].Values[sword] == 0, "no sword is not");
            T.Check(three[3].Condition == 1 && three[3].Fires && three[3].Values[health] == 19999, "19.999% is below 20%");
            T.Check(three[4].Condition == 1 && !three[4].Fires && three[4].Values[health] == 20000, "20% is not below 20%");

            ReactorDef a, b;
            Parse("WHEN input Hit IF Health < 20% of MaxHealth THEN Xyz", out a);
            Parse("WHEN input Hit IF Health < 50% of MaxHealth THEN Rage", out b);
            T.Equal(RuleRelation.FirstInsideSecond, RuleChecks.Relate(a, b, world), "below 20% is inside below 50%");
            T.Equal(RuleRelation.SecondInsideFirst, RuleChecks.Relate(b, a, world), "and the other way round");
            Parse("WHEN input Hit IF Health > 50% of MaxHealth THEN Rage", out b);
            T.Equal(RuleRelation.Disjoint, RuleChecks.Relate(a, b, world), "below 20% and above 50% never meet");
            Parse("WHEN input Hit IF Health <= 19% of MaxHealth AND Health < 1/5 of MaxHealth THEN Heal 1", out b);
            T.Equal(RuleRelation.SecondInsideFirst, RuleChecks.Relate(a, b, world), "at most 19% is inside below 20%");
            Parse("WHEN input Hit IF FireSword > 0 THEN Rage", out b);
            T.Equal(RuleRelation.Overlap, RuleChecks.Relate(a, b, world), "some hits fire both");
            Parse("WHEN input Hit ON holders of FireSword THEN Rage", out a);
            T.Equal(RuleRelation.Same, RuleChecks.Relate(a, b, world), "'for holders of' and 'if has' fire in the same states");
            Parse("WHEN input Jump IF FireSword > 0 THEN Rage", out a);
            T.Equal(RuleRelation.Unrelated, RuleChecks.Relate(a, b, world), "another trigger");
            Parse("WHEN input Hit IF Health < 0 THEN Rage", out a);
            long[] w;
            T.Equal(Truth.False, RuleChecks.CanFire(a, world, out w), "with the pack's floor, 'health below 0' can never fire");
        }

        public static void Loop_check_matches_brute_force()
        {
            T.Begin("loop check");
            const int Verbs = 8, EdgeCount = 8, Caused = 6, Depth = 4;
            VerbRow* verbs = (VerbRow*)Mem.Alloc((long)Verbs * sizeof(VerbRow));
            byte* issuerClass = (byte*)Mem.Alloc(BondIds.IssuerSlots);
            issuerClass[BondIds.ReactorIssuer] = 7;
            BondTables tables = default;
            tables.Verbs = verbs; tables.VerbCount = Verbs; tables.IssuerClass = issuerClass;

            var edges = new List<(EdgeKind kind, ushort id)>();
            ulong used = 0;
            for (ushort id = 0; edges.Count < EdgeCount; id++)
            {
                EdgeKind kind = (EdgeKind)(1 + id % 7);
                ulong hashBit = 1UL << (int)(Hash64.Mix(Reactors.KeyOf(kind, id)) & 63);
                if ((used & hashBit) != 0) continue;
                used |= hashBit;
                edges.Add((kind, id));
            }
            uint[] sortedKeys = new uint[Caused];
            for (int k = 0; k < Caused; k++) sortedKeys[k] = Reactors.KeyOf(edges[k].kind, edges[k].id);
            Array.Sort(sortedKeys);
            uint* causedKeys = (uint*)Mem.Alloc(Caused * 4);
            for (int k = 0; k < Caused; k++) causedKeys[k] = sortedKeys[k];
            ulong[] bit = new ulong[EdgeCount];

            Rng rng = new Rng(31337);
            int loops = 0, clean = 0, bounded = 0, slow = 0, refusedChains = 0, longChains = 0, heldRules = 0, heldShortDefault = 0;
            for (int round = 0; round < 8000; round++)
            {
                bool listed = rng.Chance(60);
                tables.CausedEdges = listed ? causedKeys : null;
                tables.CausedEdgeCount = listed ? Caused : 0;
                for (int k = 0; k < EdgeCount; k++)
                {
                    uint key = Reactors.KeyOf(edges[k].kind, edges[k].id);
                    bit[k] = !listed ? 1UL << (int)(Hash64.Mix(key) & 63) : k < Caused ? 1UL << Array.IndexOf(sortedKeys, key) : 0;
                    T.Check(bit[k] == RuleForm.EdgeBit(ref tables, edges[k].kind, edges[k].id), "the class of an edge");
                }

                ulong[] now = new ulong[Verbs], atClose = new ulong[Verbs];
                bool[] known = new bool[Verbs], grant = new bool[Verbs];
                int[] defaultFrames = new int[Verbs];
                for (int v = 0; v < Verbs; v++)
                {
                    verbs[v] = default;
                    grant[v] = rng.Chance(50);
                    verbs[v].Recipe = grant[v] ? Recipe.FlagGrant : Recipe.Send;
                    verbs[v].IssuerClasses = 1 << 7; verbs[v].MaxTargets = 1; verbs[v].MaxFrames = 100;
                    if (grant[v]) verbs[v].DefaultFrames = defaultFrames[v] = new[] { 0, 0, 2, 10 }[rng.Below(4)];
                    known[v] = !rng.Chance(3);
                    for (int k = 0; k < EdgeCount; k++)
                    {
                        if (rng.Chance(10)) now[v] |= bit[k];
                        if (grant[v] && rng.Chance(12)) atClose[v] |= bit[k];
                    }
                    if (known[v]) { verbs[v].Causes = now[v]; verbs[v].CausesAtClose = atClose[v]; verbs[v].Flags = VerbFlags.CausesKnown; }
                }
                int n = 1 + rng.Below(7);
                ReactorDef[] rules = new ReactorDef[n];
                int[] trigger = new int[n];
                for (int i = 0; i < n; i++)
                {
                    trigger[i] = rng.Below(EdgeCount);
                    var edge = edges[trigger[i]];
                    rules[i].Edge = edge.kind; rules[i].EdgeId = edge.id;
                    rules[i].Class = (ClassKind)rng.Below(3); rules[i].ClassArg = rules[i].Class == ClassKind.Any ? 0u : (uint)rng.Below(2);
                    rules[i].EffectCount = (byte)(1 + rng.Below(2));
                    fixed (Effect* fx = &rules[i].E0)
                    {
                        for (int e = 0; e < rules[i].EffectCount; e++)
                            fx[e] = new Effect((ushort)rng.Below(Verbs), 1, new[] { 0, 0, 2, 3, 4, 9 }[rng.Below(6)], rng.Chance(75) ? EffectTo.Self : EffectTo.Other);
                    }
                    if (rng.Chance(15)) rules[i].Flags = ReactorFlags.Once;
                    if (RuleForm.EndOf(edge.kind) != EdgeKind.None && rng.Chance(30))
                    {
                        int firstGrant = Array.IndexOf(grant, true);
                        if (firstGrant >= 0)
                        {
                            rules[i].Flags |= ReactorFlags.Held;
                            fixed (Effect* fx = &rules[i].E0)
                            {
                                for (int e = 0; e < rules[i].EffectCount; e++)
                                {
                                    int v = rng.Below(Verbs);
                                    while (!grant[v]) v = (v + 1) % Verbs;
                                    fx[e].Verb = (ushort)v;
                                    fx[e].Frames = 0;
                                }
                            }
                            heldRules++;
                        }
                    }
                }

                bool[,] soon = new bool[n, n], any = new bool[n, n];
                for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    ulong wanted = bit[trigger[j]];
                    bool apart = rules[i].Class != ClassKind.Any && rules[i].Class == rules[j].Class && rules[i].ClassArg != rules[j].ClassArg;
                    bool later = false;
                    ReactorDef from = rules[i];
                    bool held = (from.Flags & ReactorFlags.Held) != 0;
                    Effect* fx = &from.E0;
                    for (int e = 0; e < from.EffectCount; e++)
                    {
                        if (fx[e].To == EffectTo.Self && apart) continue;
                        int v = fx[e].Verb;
                        if (!known[v]) { soon[i, j] = true; continue; }
                        if (held)
                        {
                            if ((now[v] & wanted) != 0) soon[i, j] = true;
                            if ((atClose[v] & wanted) != 0) { later = true; if (defaultFrames[v] > 0 && defaultFrames[v] < Depth) heldShortDefault++; }
                            continue;
                        }
                        int frames = fx[e].Frames != 0 ? fx[e].Frames : defaultFrames[v];
                        if ((now[v] & wanted) != 0) soon[i, j] = true;
                        if (grant[v] && frames > 0 && (atClose[v] & wanted) != 0) { if (frames < Depth) soon[i, j] = true; else later = true; }
                    }
                    any[i, j] = soon[i, j] || later;
                    T.Check(soon[i, j] == RuleForm.Feeds(ref rules[i], ref rules[j], ref tables, Depth), "Feeds differs from its definition");
                    T.Check(later == RuleForm.FeedsLater(ref rules[i], ref rules[j], ref tables, Depth), "FeedsLater differs from its definition");
                }
                bool[] once = new bool[n];
                for (int i = 0; i < n; i++) once[i] = (rules[i].Flags & ReactorFlags.Once) != 0;
                bool[,] reachSoon = Closure(soon, n, null), reachAny = Closure(any, n, null);
                bool[,] plainSoon = Closure(soon, n, once), plainAny = Closure(any, n, once);

                bool fastKnot = false;
                int knots = 0;
                for (int i = 0; i < n; i++)
                {
                    if (reachSoon[i, i]) fastKnot = true;
                    if (!reachAny[i, i]) continue;
                    bool first = true;
                    for (int j = 0; j < i; j++) if (reachAny[i, j] && reachAny[j, i]) first = false;
                    if (first) knots++;
                }

                LoopReport report = Loops.Check(rules, ref tables, Depth);
                T.Equal(fastKnot, report.LongestChain < 0, "a chain that can go round");
                T.Equal(knots, report.Loops.Count, "one report per knot of rules");
                if (knots > 0) loops++; else clean++;
                foreach (Loop loop in report.Loops)
                {
                    LoopKind expected = LoopKind.Bounded;
                    for (int i = 0; i < n; i++)
                    {
                        bool inKnot = i == loop.Path[0] || (reachAny[i, loop.Path[0]] && reachAny[loop.Path[0], i]);
                        if (inKnot && plainSoon[i, i]) expected = LoopKind.Fast;
                        else if (inKnot && plainAny[i, i] && expected == LoopKind.Bounded) expected = LoopKind.Slow;
                    }
                    T.Equal(expected, loop.Kind, "the kind of loop");
                    if (loop.Kind == LoopKind.Bounded) bounded++;
                    if (loop.Kind == LoopKind.Slow) slow++;
                    bool real = true;
                    for (int i = 0; i < loop.Path.Length; i++)
                    {
                        int from = loop.Path[i], to = loop.Path[(i + 1) % loop.Path.Length];
                        if (!(loop.Kind == LoopKind.Fast ? soon[from, to] : any[from, to])) real = false;
                        if (loop.Kind != LoopKind.Bounded && once[from]) real = false;
                    }
                    T.Check(real, "the witness of a loop is not a loop of that kind");
                }
                if (!fastKnot)
                {
                    int longest = 0;
                    for (int i = 0; i < n; i++) longest = Math.Max(longest, SlowLongest(soon, n, i, true));
                    T.Equal(longest, report.LongestChain, "the longest chain");
                    if (longest >= 3) longChains++;
                }

                int added = rng.Below(n);
                Reactors store = Reactors.Create(8, 8);
                for (int i = 0; i < n; i++) if (i != added) T.Check(store.Define(ref rules[i]) >= 0, "stored");
                bool knot = false;
                for (int c = 0; c < n; c++) if (reachSoon[c, c] && (c == added || reachSoon[c, added] || reachSoon[added, c])) knot = true;
                int chain = knot ? -1 : SlowLongest(soon, n, added, true) + SlowLongest(soon, n, added, false) - 1;
                T.Equal(chain, RuleForm.ChainWith(store, ref rules[added], ref tables, Depth), "ChainWith");
                if (knot) refusedChains++;
                store.Dispose();
            }
            T.Check(loops > 500 && clean > 500 && bounded > 20 && slow > 20 && refusedChains > 300 && longChains > 100 && heldRules > 2000 && heldShortDefault > 300,
                    "coverage: " + loops + " with loops, " + clean + " without, " + bounded + " bounded, " + slow + " slow, " + refusedChains + " refused, " + longChains + " long chains, "
                    + heldRules + " held rules, " + heldShortDefault + " held closes of a verb whose own default ends soon");
            Mem.Free(verbs);
            Mem.Free(issuerClass);
            Mem.Free(causedKeys);

            using (Rig rig = new Rig(64, BondConfig.Default))
            {
                rig.FillCauses();
                BondTables toy = rig.Tables;
                ReactorDef ping, pong, a, b;
                Parse("WHEN event Invisible starts THEN RevokeInvisible", out ping);
                Parse("WHEN event Invisible ends THEN Invisible", out pong);
                LoopReport r = Loops.Check(new[] { ping, pong }, ref toy);
                T.Check(r.Loops.Count == 1 && r.Loops[0].Kind == LoopKind.Fast && r.Loops[0].Path.Length == 2, "ping and pong feed each other at once");
                T.Check(!r.CapNeverCuts(3), "so the cap is what stops them");
                r = Loops.Check(new[] { pong }, ref toy);
                T.Check(r.Loops.Count == 0 && r.CapNeverCuts(3), "pong alone does not loop: someone else has to end the invisibility");

                Parse("WHEN event Invisible ends THEN Invisible for 200 frames", out a);
                r = Loops.Check(new[] { a }, ref toy);
                T.Check(r.Loops.Count == 1 && r.Loops[0].Kind == LoopKind.Slow, "a rule that restarts itself 200 frames later is a slow loop");
                T.Check(r.CapNeverCuts(3), "each round is a new chain, so the cap never cuts it");
                Parse("WHEN event Invisible ends THEN Invisible for 2 frames", out a);
                r = Loops.Check(new[] { a }, ref toy);
                T.Check(r.Loops.Count == 1 && r.Loops[0].Kind == LoopKind.Fast && !r.CapNeverCuts(3), "2 frames later is inside the cap's window: fast");
                Parse("WHEN event Invisible ends THEN Invisible ONCE", out pong);
                r = Loops.Check(new[] { ping, pong }, ref toy);
                T.Check(r.Loops.Count == 1 && r.Loops[0].Kind == LoopKind.Bounded, "with ONCE it ends by itself");

                Parse("WHEN input Hit IF Health < 20% of MaxHealth AND FireSword > 0 THEN Xyz for 30 frames", out a);
                Parse("WHEN input Jump IF Vulnerable > 0 THEN Xyz for 12 frames", out b);
                ReactorDef c, d;
                Parse("WHEN input Hit THEN Rage for 30 frames", out c);
                Parse("WHEN event Raging starts THEN Speed 2000 for 60 frames", out d);
                r = Loops.Check(new[] { a, b, c, d }, ref toy);
                T.Check(r.Loops.Count == 0 && r.LongestChain == 2 && r.CapNeverCuts(3), "the sentences of the plan: no loop, longest chain 2 (hit, rage, speed)");

                T.Equal(1, RuleForm.ChainWith(rig.Bond.Reactors, ref c, ref toy, 4), "alone, the hit rule is a chain of 1");
                T.Check(rig.Bond.DefineReactor(ref d) >= 0, "store the speed rule");
                T.Equal(2, RuleForm.ChainWith(rig.Bond.Reactors, ref c, ref toy, 4), "with the speed rule stored, a chain of 2");
                T.Check(rig.Bond.DefineReactor(ref ping) >= 0, "store ping");
                T.Equal(-1, RuleForm.ChainWith(rig.Bond.Reactors, ref pong, ref toy, 4), "pong would close a loop with ping (the run-time test does not count ONCE)");
            }
            using (Rig rig = new Rig(64, BondConfig.Default))
            {
                BondTables unknown = rig.Tables;
                ReactorDef a;
                Parse("WHEN input Jump THEN Xyz", out a);
                T.Equal(-1, RuleForm.ChainWith(rig.Bond.Reactors, ref a, ref unknown, 4), "without a cause list nothing can be proven safe");
            }
        }

        static bool[,] Closure(bool[,] arc, int n, bool[] skip)
        {
            bool[,] reach = new bool[n, n];
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                reach[i, j] = arc[i, j] && (skip == null || (!skip[i] && !skip[j]));
            for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                if (reach[i, k] && reach[k, j]) reach[i, j] = true;
            return reach;
        }

        static int SlowLongest(bool[,] arc, int n, int from, bool forward)
        {
            int best = 0;
            for (int j = 0; j < n; j++)
                if (forward ? arc[from, j] : arc[j, from]) best = Math.Max(best, SlowLongest(arc, n, j, forward));
            return best + 1;
        }
    }
}
