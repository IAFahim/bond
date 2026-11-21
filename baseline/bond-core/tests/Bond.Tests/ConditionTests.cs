using System;
using System.Collections.Generic;
using Bond.Author;

namespace Bond.Tests
{
    /// <summary>The static checks on rule conditions, against brute force and against planted solutions.</summary>
    static class ConditionTests
    {
        const int Health = 0, MaxHealth = 1, Flag = 2, Other = 3;

        static Domain GameDomain()
        {
            return new Domain(4).Set(Health, 0, 1000000).Set(MaxHealth, 1, 1000000).Set(Flag, 0, 1).Set(Other, 0, 1000000);
        }

        public static void Rules_a_designer_would_write()
        {
            T.Begin("conditions: known cases");
            Domain d = GameDomain();
            Atom below20 = Atom.Ratio(Health, Rel.Lt, 20, 100, MaxHealth);
            Atom below30 = Atom.Ratio(Health, Rel.Lt, 30, 100, MaxHealth);
            Atom above50 = Atom.Ratio(Health, Rel.Gt, 50, 100, MaxHealth);
            Atom holds = Atom.Const(Flag, Rel.Gt, 0);

            long[] w;
            T.Equal(Truth.True, Conditions.Satisfiable(new[] { below20, holds }, d, out w), "below 20% and holds the weapon: possible");
            T.Check(w != null && below20.Eval(w) && holds.Eval(w), "and the witness really satisfies it");
            T.Equal(Truth.False, Conditions.Overlap(new[] { below20 }, new[] { above50 }, d), "below 20% and above 50% of the same max: never");
            T.Equal(Truth.True, Conditions.Implies(new[] { below20 }, new[] { below30 }, d), "below 20% implies below 30% (the second rule covers the first)");
            T.Equal(Truth.False, Conditions.Implies(new[] { below30 }, new[] { below20 }, d), "below 30% does not imply below 20%");
            T.Equal(Truth.True, Conditions.Overlap(new[] { below20, holds }, new[] { below30 }, d), "these two rules can both fire");
            T.Equal(Truth.False, Conditions.Satisfiable(new[] { holds, Atom.Const(Flag, Rel.Ne, 1) }, d), "a flag in 0..1 that is on and not 1: never");
            T.Equal(Truth.True, Conditions.AlwaysTrue(new[] { Atom.Const(Health, Rel.Ge, 0) }, d), "health >= 0 says nothing: always true");
            T.Equal(Truth.False, Conditions.AlwaysTrue(new[] { Atom.Const(Health, Rel.Gt, 5) }, d), "health > 5 is a real condition");
            T.Equal(Truth.False, Conditions.Satisfiable(new[] { Atom.Const(Health, Rel.Lt, 0) }, d), "health below its floor: never");

            // Contradictions through a cycle. A plain descent would need a million steps here; the closure sees them at once.
            T.Equal(Truth.False, Conditions.Satisfiable(new[] { Atom.Ratio(Health, Rel.Lt, 1, 1, Other), Atom.Ratio(Other, Rel.Lt, 1, 1, Health) }, d), "A < B and B < A");
            T.Equal(Truth.False, Conditions.Satisfiable(new[] { Atom.Ratio(Health, Rel.Lt, 1, 1, Other), Atom.Ratio(Other, Rel.Le, 1, 1, MaxHealth), Atom.Ratio(MaxHealth, Rel.Le, 1, 1, Health) }, d), "A < B <= C <= A");
            T.Equal(Truth.False, Conditions.Satisfiable(new[] { Atom.Ratio(Health, Rel.Lt, 9999, 10000, Other), Atom.Ratio(Other, Rel.Lt, 9999, 10000, Health), Atom.Const(Health, Rel.Ge, 1) }, d), "A < 99.99% of B and B < 99.99% of A");
            T.Equal(Truth.True, Conditions.Satisfiable(new[] { Atom.Ratio(Health, Rel.Le, 1, 1, Other), Atom.Ratio(Other, Rel.Le, 1, 1, Health) }, d, out w), "A <= B and B <= A: equal values");
            T.Check(w != null && w[Health] == w[Other], "witness has them equal");
            T.Equal(Truth.True, Conditions.Satisfiable(new[] { Atom.Ratio(Health, Rel.Eq, 1, 2, MaxHealth), Atom.Const(MaxHealth, Rel.Eq, 1000) }, d, out w), "exactly half of 1000");
            T.Check(w != null && w[Health] == 500, "witness is 500");
            T.Equal(Truth.False, Conditions.Satisfiable(new[] { Atom.Ratio(Health, Rel.Eq, 1, 2, MaxHealth), Atom.Const(MaxHealth, Rel.Eq, 1001) }, d), "exactly half of 1001: no integer does that");

            // Outside the fragment the answer is Unknown, never a guess.
            T.Equal(Truth.Unknown, Conditions.Satisfiable(new[] { Atom.Ratio(Health, Rel.Lt, -5, 100, MaxHealth) }, d), "a negative ratio is outside the fragment");
        }

        static bool Brute(IReadOnlyList<Atom> atoms, Domain d, long[] point, int v)
        {
            if (v == d.Count)
            {
                for (int i = 0; i < atoms.Count; i++) if (!atoms[i].Eval(point)) return false;
                return true;
            }
            for (long x = d.Lo[v]; x <= d.Hi[v]; x++)
            {
                point[v] = x;
                if (Brute(atoms, d, point, v + 1)) return true;
            }
            return false;
        }

        static Atom RandomAtom(ref Rng rng, int variables, int coefficient, int constant)
        {
            Rel op = (Rel)rng.Below(6);
            int x = rng.Below(variables);
            if (rng.Chance(40)) return Atom.Const(x, op, rng.Range(-constant, constant));
            return Atom.Ratio(x, op, rng.Range(1, coefficient), rng.Range(1, coefficient), rng.Below(variables));
        }

        public static void Exact_on_small_boxes()
        {
            T.Begin("conditions: brute force");
            Rng rng = new Rng(123);
            int sat = 0, unsat = 0, implied = 0;
            for (int round = 0; round < 30000; round++)
            {
                int variables = rng.Range(1, 3);
                Domain d = new Domain(variables);
                for (int v = 0; v < variables; v++) { int lo = rng.Range(-5, 2); d.Set(v, lo, lo + rng.Range(0, 7)); }
                var atoms = new List<Atom>();
                for (int i = rng.Range(1, 5); i > 0; i--) atoms.Add(RandomAtom(ref rng, variables, 4, 6));

                bool expected = Brute(atoms, d, new long[variables], 0);
                long[] w;
                Truth got = Conditions.Satisfiable(atoms, d, out w);
                T.Check(got != Truth.Unknown, "small boxes are always decided");
                T.Equal(expected ? Truth.True : Truth.False, got, "satisfiable");
                if (got == Truth.True)
                {
                    bool inside = true;
                    for (int v = 0; v < variables; v++) inside &= w[v] >= d.Lo[v] && w[v] <= d.Hi[v];
                    for (int i = 0; i < atoms.Count; i++) inside &= atoms[i].Eval(w);
                    T.Check(inside, "the witness is inside the domain and satisfies every atom");
                }
                if (expected) sat++; else unsat++;

                if (round % 3 != 0) continue;
                var b = new List<Atom>();
                for (int i = rng.Range(1, 2); i > 0; i--) b.Add(RandomAtom(ref rng, variables, 4, 6));
                // a implies b  is the same as: no point satisfies a and breaks an atom of b
                bool holdsEverywhere = true;
                foreach (Atom atom in b)
                {
                    var probe = new List<Atom>(atoms) { atom.Negate() };
                    if (Brute(probe, d, new long[variables], 0)) { holdsEverywhere = false; break; }
                }
                T.Equal(holdsEverywhere ? Truth.True : Truth.False, Conditions.Implies(atoms, b, d), "implies");
                if (holdsEverywhere) implied++;
            }
            T.Check(sat > 3000 && unsat > 3000 && implied > 500, "both answers are common (sat " + sat + ", unsat " + unsat + ", implied " + implied + ")");
        }

        public static void Never_wrong_on_large_ranges()
        {
            T.Begin("conditions: planted solutions");
            Rng rng = new Rng(321);
            int decided = 0, unknown = 0, provenFalse = 0;
            for (int round = 0; round < 20000; round++)
            {
                int variables = rng.Range(2, 5);
                Domain d = new Domain(variables);
                long[] planted = new long[variables];
                for (int v = 0; v < variables; v++)
                {
                    long lo = rng.Chance(50) ? 0 : -(long)rng.Below(1000000);
                    long hi = lo + rng.Below(2000000000);
                    d.Set(v, lo, hi);
                    planted[v] = lo + (long)(rng.Next() % (ulong)(hi - lo + 1));
                }
                // Every atom is true at the planted point, so the system has a solution by construction.
                var atoms = new List<Atom>();
                int wanted = rng.Range(1, 6), guard = 0;
                while (atoms.Count < wanted && guard++ < 200)
                {
                    Atom a = rng.Chance(35)
                        ? Atom.Const(rng.Below(variables), (Rel)rng.Below(6), planted[rng.Below(variables)] + rng.Range(-3, 3))
                        : Atom.Ratio(rng.Below(variables), (Rel)rng.Below(6), rng.Range(1, 10000), rng.Range(1, 10000), rng.Below(variables));
                    if (a.Eval(planted)) atoms.Add(a);
                }
                long[] w;
                Truth got = Conditions.Satisfiable(atoms, d, out w);
                T.Check(got != Truth.False, "a system with a known solution is never called impossible");
                if (got == Truth.True)
                {
                    bool ok = true;
                    for (int v = 0; v < variables; v++) ok &= w[v] >= d.Lo[v] && w[v] <= d.Hi[v];
                    foreach (Atom a in atoms) ok &= a.Eval(w);
                    T.Check(ok, "the witness is real");
                    decided++;
                }
                else unknown++;

                // And one extra atom that is false at every point of a tiny box around nothing: add a contradiction.
                if (round % 4 == 0 && atoms.Count > 0)
                {
                    var broken = new List<Atom>(atoms) { atoms[0].Negate() };
                    Truth t = Conditions.Satisfiable(broken, d, out w);
                    T.Check(t != Truth.True, "an atom and its negation are never both satisfied");
                    if (t == Truth.False) provenFalse++;
                }
            }
            T.Check(decided > 15000, "most large systems are decided (" + decided + " decided, " + unknown + " unknown)");
            T.Check(provenFalse > 3000, "contradictions are proven (" + provenFalse + ")");
            Console.WriteLine("        large ranges: " + decided + " decided, " + unknown + " unknown (budget), " + provenFalse + " contradictions proven");
        }
    }
}
