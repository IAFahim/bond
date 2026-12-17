namespace Bond.Tests
{
    static class DefinitionTests
    {
        static readonly int LastId = BondConfig.Default.ReactorDefs - 1;

        static readonly ushort[] GrantVerbs = { Rig.VSpeed, Rig.VInvisible, Rig.VVulnerable, Rig.VRage, Rig.VXyz, Rig.VAura };

        static readonly ushort[] VerbsARuleMayRun =
        {
            Rig.VHit, Rig.VHeal, Rig.VSpeed, Rig.VInvisible, Rig.VRevokeInvisible, Rig.VArm, Rig.VMoveTo,
            Rig.VAura, Rig.VVulnerable, Rig.VRage, Rig.VXyz, Rig.VRevokeAny,
        };

        static bool IsGrantVerb(ushort verb) => System.Array.IndexOf(GrantVerbs, verb) >= 0;

        static bool EffectsAreVerbsARuleMayRun(in ReactorDef d)
        {
            for (int i = 0; i < d.EffectCount; i++)
                if (System.Array.IndexOf(VerbsARuleMayRun, EffectAt(d, i).Verb) < 0) return false;
            return true;
        }

        static bool HasAnEnd(EdgeKind edge) => edge == EdgeKind.EventEnter || edge == EdgeKind.ClipStart || edge == EdgeKind.AreaEnter
                                               || edge == EdgeKind.ContactEnter || edge == EdgeKind.TriggerEnter;

        static bool ShapeIsRight(in ReactorDef d)
        {
            if (d.Edge == EdgeKind.None || d.Edge >= EdgeKind.Count) return false;
            if (d.Class > ClassKind.Holds) return false;
            if (d.CondCount > 4 || d.EffectCount < 1 || d.EffectCount > 4) return false;
            for (int i = 0; i < d.CondCount; i++)
            {
                Cond c = CondAt(d, i);
                if (c.Op > Cmp.Ne) return false;
                if (c.Form != CondForm.ValueConst && c.Form != CondForm.Level && !(c.Form == CondForm.ValueRatio && c.Den > 0)) return false;
            }
            for (int i = 0; i < d.EffectCount; i++)
                if (EffectAt(d, i).To > EffectTo.Other) return false;
            return true;
        }

        static bool HeldHasAnEnd(in ReactorDef d) => (d.Flags & ReactorFlags.Held) == 0 || HasAnEnd(d.Edge);

        static bool HeldEffectsAreOpenGrants(in ReactorDef d)
        {
            if ((d.Flags & ReactorFlags.Held) == 0) return true;
            for (int i = 0; i < d.EffectCount; i++)
            {
                Effect e = EffectAt(d, i);
                if (e.Frames != 0 || !IsGrantVerb(e.Verb)) return false;
            }
            return true;
        }

        static Cond CondAt(in ReactorDef d, int i) => i == 0 ? d.C0 : i == 1 ? d.C1 : i == 2 ? d.C2 : d.C3;

        static Effect EffectAt(in ReactorDef d, int i) => i == 0 ? d.E0 : i == 1 ? d.E1 : i == 2 ? d.E2 : d.E3;

        static ReactorDef Random(ref Rng rng)
        {
            var d = new ReactorDef
            {
                Edge = (EdgeKind)(rng.Chance(85) ? rng.Range(1, 7) : rng.Range(0, 9)),
                EdgeId = (ushort)rng.Below(4),
                Flags = (ReactorFlags)rng.Below(4),
                Class = (ClassKind)(rng.Chance(95) ? rng.Below(4) : rng.Range(4, 6)),
                ClassArg = (uint)rng.Below(3),
                CondCount = (byte)(rng.Chance(95) ? rng.Below(3) : rng.Range(3, 5)),
                EffectCount = (byte)(rng.Chance(92) ? rng.Range(1, 2) : rng.Chance(50) ? 0 : rng.Range(3, 5)),
            };
            d.C0 = RandomCond(ref rng);
            d.C1 = RandomCond(ref rng);
            d.C2 = RandomCond(ref rng);
            d.C3 = RandomCond(ref rng);
            d.E0 = RandomEffect(ref rng);
            d.E1 = RandomEffect(ref rng);
            d.E2 = RandomEffect(ref rng);
            d.E3 = RandomEffect(ref rng);
            return d;
        }

        static Cond RandomCond(ref Rng rng) => new Cond
        {
            Form = (CondForm)(rng.Chance(95) ? rng.Range(1, 3) : rng.Chance(50) ? 0 : 4),
            Op = (Cmp)(rng.Chance(95) ? rng.Below(6) : rng.Range(6, 7)),
            A = (ushort)rng.Below(4),
            B = (ushort)rng.Below(4),
            Num = rng.Range(-5, 100),
            Den = rng.Chance(90) ? rng.Range(1, 100) : rng.Range(-2, 0),
        };

        static Effect RandomEffect(ref Rng rng) => new Effect
        {
            Verb = (ushort)(rng.Chance(95) ? rng.Below(Rig.VerbCount) : rng.Range(Rig.VerbCount, Rig.VerbCount + 3)),
            To = (EffectTo)(rng.Chance(97) ? rng.Below(2) : 2),
            Amount = rng.Range(1, 500),
            Frames = rng.Chance(50) ? 0 : rng.Range(1, 30),
        };

        public static void A_definition_is_taken_exactly_when_its_rules_allow_it()
        {
            T.Begin(nameof(A_definition_is_taken_exactly_when_its_rules_allow_it));
            var rng = new Rng(0xD3F1E5);
            int taken = 0, heldTaken = 0, heldRefusedForAnEnd = 0, heldRefusedForAGrant = 0, checkedDefinitions = 0;
            Rig rig = new Rig(4, BondConfig.Default);
            try
            {
                for (int n = 0; n < 40000; n++)
                {
                    ReactorDef d = Random(ref rng);
                    bool shape = ShapeIsRight(d);
                    bool wellFormed = shape && HeldHasAnEnd(d);
                    bool allowed = wellFormed && HeldEffectsAreOpenGrants(d) && EffectsAreVerbsARuleMayRun(d);
                    string what = "definition " + n + " edge " + d.Edge + " flags " + d.Flags + " effects " + d.EffectCount;

                    T.Equal(wellFormed, Reactors.IsWellFormed(ref d), what + ": IsWellFormed");
                    T.Equal(allowed, rig.Bond.DefineReactorAt(LastId, ref d), what + ": DefineReactorAt");
                    if (allowed) T.Check(rig.Bond.UndefineReactor(LastId), what + ": the unused definition at the last id is freed");
                    int id = rig.Bond.DefineReactor(ref d);
                    T.Equal(allowed, id >= 0, what + ": DefineReactor gave " + id);
                    checkedDefinitions++;
                    if (id >= 0) taken++;
                    bool held = (d.Flags & ReactorFlags.Held) != 0;
                    if (held && allowed) heldTaken++;
                    if (held && shape && !HasAnEnd(d.Edge)) heldRefusedForAnEnd++;
                    if (held && wellFormed && EffectsAreVerbsARuleMayRun(d) && !HeldEffectsAreOpenGrants(d)) heldRefusedForAGrant++;
                    if (taken > 0 && taken % 200 == 0 && id >= 0)
                    {
                        rig.Dispose();
                        rig = new Rig(4, BondConfig.Default);
                    }
                }
            }
            finally
            {
                rig.Dispose();
            }
            T.Check(heldTaken > 500 && heldRefusedForAnEnd > 500 && heldRefusedForAGrant > 500,
                "each held rule is reached: taken " + heldTaken + ", refused for no end " + heldRefusedForAnEnd + ", refused for an effect that is not an open grant " + heldRefusedForAGrant + " of " + checkedDefinitions);
        }
    }
}
