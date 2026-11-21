using System;
using System.Collections.Generic;
using System.Numerics;

namespace Bond.Author
{
    public enum Rel { Lt = 0, Le = 1, Gt = 2, Ge = 3, Eq = 4, Ne = 5 }

    /// <summary>The answer of a static check. Unknown is honest: it is never a guess.</summary>
    public enum Truth { False = 0, True = 1, Unknown = 2 }

    /// <summary>
    /// One condition of a rule, over integer variables (values, stats, flags; an event level is a variable in 0..1).
    ///     Const :  X op C
    ///     Ratio :  Den * X  op  Num * Y        ("X is below Num/Den of Y"; Num and Den positive)
    /// </summary>
    public readonly struct Atom
    {
        public readonly int X;
        public readonly int Y;      // -1 for a Const atom
        public readonly Rel Op;
        public readonly long Num;   // Const: the constant
        public readonly long Den;

        Atom(int x, Rel op, int y, long num, long den) { X = x; Op = op; Y = y; Num = num; Den = den; }

        public static Atom Const(int x, Rel op, long c) { return new Atom(x, op, -1, c, 1); }

        public static Atom Ratio(int x, Rel op, long num, long den, int y) { return new Atom(x, op, y, num, den); }

        public bool IsConst { get { return Y < 0; } }

        public Atom Negate()
        {
            Rel n;
            switch (Op)
            {
                case Rel.Lt: n = Rel.Ge; break;
                case Rel.Le: n = Rel.Gt; break;
                case Rel.Gt: n = Rel.Le; break;
                case Rel.Ge: n = Rel.Lt; break;
                case Rel.Eq: n = Rel.Ne; break;
                default: n = Rel.Eq; break;
            }
            return new Atom(X, n, Y, Num, Den);
        }

        public bool Eval(long[] values)
        {
            BigInteger left, right;
            if (IsConst) { left = values[X]; right = Num; }
            else { left = (BigInteger)Den * values[X]; right = (BigInteger)Num * values[Y]; }
            switch (Op)
            {
                case Rel.Lt: return left < right;
                case Rel.Le: return left <= right;
                case Rel.Gt: return left > right;
                case Rel.Ge: return left >= right;
                case Rel.Eq: return left == right;
                default: return left != right;
            }
        }

        public override string ToString()
        {
            string[] ops = { "<", "<=", ">", ">=", "==", "!=" };
            return IsConst ? "v" + X + " " + ops[(int)Op] + " " + Num
                           : Den + "*v" + X + " " + ops[(int)Op] + " " + Num + "*v" + Y;
        }
    }

    /// <summary>The range of every variable. A fold floor and ceiling from the pack go here.</summary>
    public sealed class Domain
    {
        public readonly long[] Lo;
        public readonly long[] Hi;

        public Domain(int variables)
        {
            Lo = new long[variables];
            Hi = new long[variables];
            for (int i = 0; i < variables; i++) { Lo[i] = int.MinValue; Hi[i] = int.MaxValue; }
        }

        public int Count { get { return Lo.Length; } }

        public Domain Set(int variable, long lo, long hi) { Lo[variable] = lo; Hi[variable] = hi; return this; }
    }

    /// <summary>
    /// Static checks on rule conditions: can this ever be true, does one rule cover another, can two rules
    /// both fire. A condition list is a conjunction (AND).
    ///
    /// Why this is exact where it answers
    ///   Every atom is rewritten to the form  a*X - b*Y &lt;= c  with a, b &gt; 0 (or to a plain bound). Systems of
    ///   that form are "monotone": if two points satisfy them, so do their componentwise max and min. So if
    ///   any solution exists there is a greatest one, and pushing upper bounds down until nothing changes
    ///   finds it. If it finds one, that point is a real witness and is checked against the original atoms.
    ///   If a bound crosses, no solution exists. Every step only removes points that cannot be solutions.
    ///
    /// Why it can say Unknown
    ///   Integer feasibility of these systems is NP-complete in the weak sense: over 32-bit ranges a hostile
    ///   input can need a very long descent. The solver first closes cycles by composing constraints (this
    ///   settles the usual "A below 20% of B and A above 50% of B" at once), then descends with a budget.
    ///   When the budget ends it says Unknown. It never returns a wrong True or a wrong False.
    /// </summary>
    public static class Conditions
    {
        public const int DefaultBudget = 4000;
        const int MaxConstraints = 512;
        const int MaxSplits = 12;

        struct Mono
        {
            public int X, Y;            // a*X - b*Y <= c
            public BigInteger A, B, C;
        }

        // ---------------------------------------------------------------------------------
        //  Public checks
        // ---------------------------------------------------------------------------------

        /// <summary>Can all atoms hold at once? On True, witness holds one assignment that does.</summary>
        public static Truth Satisfiable(IReadOnlyList<Atom> atoms, Domain domain, out long[] witness, int budget = DefaultBudget)
        {
            witness = null;
            var splits = new List<int>();
            for (int i = 0; i < atoms.Count; i++) if (atoms[i].Op == Rel.Ne) splits.Add(i);
            if (splits.Count > MaxSplits) return Truth.Unknown;

            bool unknown = false;
            var branch = new Atom[atoms.Count];
            for (int choice = 0; choice < (1 << splits.Count); choice++)
            {
                for (int i = 0; i < atoms.Count; i++) branch[i] = atoms[i];
                for (int k = 0; k < splits.Count; k++)
                {
                    Atom a = atoms[splits[k]];
                    Rel side = ((choice >> k) & 1) == 0 ? Rel.Lt : Rel.Gt;      // X != Y  is  X < Y  or  X > Y
                    branch[splits[k]] = a.IsConst ? Atom.Const(a.X, side, a.Num) : Atom.Ratio(a.X, side, a.Num, a.Den, a.Y);
                }
                long[] w;
                Truth t = SolveConvex(branch, domain, out w, budget);
                if (t == Truth.True)
                {
                    // The witness is checked against the original atoms. A failure here would be a solver bug.
                    for (int i = 0; i < atoms.Count; i++) if (!atoms[i].Eval(w)) return Truth.Unknown;
                    witness = w;
                    return Truth.True;
                }
                if (t == Truth.Unknown) unknown = true;
            }
            return unknown ? Truth.Unknown : Truth.False;
        }

        public static Truth Satisfiable(IReadOnlyList<Atom> atoms, Domain domain)
        {
            long[] witness;
            return Satisfiable(atoms, domain, out witness);
        }

        /// <summary>Whenever all of a hold, do all of b hold? ("rule a is covered by rule b")</summary>
        public static Truth Implies(IReadOnlyList<Atom> a, IReadOnlyList<Atom> b, Domain domain, int budget = DefaultBudget)
        {
            bool unknown = false;
            var probe = new List<Atom>(a.Count + 1);
            for (int i = 0; i < b.Count; i++)
            {
                probe.Clear();
                probe.AddRange(a);
                probe.Add(b[i].Negate());
                long[] witness;
                Truth t = Satisfiable(probe, domain, out witness, budget);
                if (t == Truth.True) return Truth.False;     // a holds and b[i] fails at the witness
                if (t == Truth.Unknown) unknown = true;
            }
            return unknown ? Truth.Unknown : Truth.True;
        }

        /// <summary>Can both rules be true for the same unit at the same time?</summary>
        public static Truth Overlap(IReadOnlyList<Atom> a, IReadOnlyList<Atom> b, Domain domain, int budget = DefaultBudget)
        {
            var both = new List<Atom>(a.Count + b.Count);
            both.AddRange(a);
            both.AddRange(b);
            long[] witness;
            return Satisfiable(both, domain, out witness, budget);
        }

        /// <summary>Is the condition true for every possible state? (then it says nothing)</summary>
        public static Truth AlwaysTrue(IReadOnlyList<Atom> atoms, Domain domain, int budget = DefaultBudget)
        {
            return Implies(new Atom[0], atoms, domain, budget);
        }

        // ---------------------------------------------------------------------------------
        //  The solver for one convex branch (no Ne atoms)
        // ---------------------------------------------------------------------------------

        static BigInteger FloorDiv(BigInteger n, BigInteger d)
        {
            BigInteger r;
            BigInteger q = BigInteger.DivRem(n, d, out r);
            if (!r.IsZero && ((r.Sign < 0) != (d.Sign < 0))) q -= 1;
            return q;
        }

        static BigInteger CeilDiv(BigInteger n, BigInteger d) { return -FloorDiv(-n, d); }

        static Truth SolveConvex(Atom[] atoms, Domain domain, out long[] witness, int budget)
        {
            witness = null;
            int n = domain.Count;
            var lo = new BigInteger[n];
            var hi = new BigInteger[n];
            for (int i = 0; i < n; i++) { lo[i] = domain.Lo[i]; hi[i] = domain.Hi[i]; }
            var cons = new List<Mono>();

            // 1. Rewrite every atom as bounds or as a*X - b*Y <= c.
            for (int i = 0; i < atoms.Length; i++)
            {
                Atom a = atoms[i];
                if ((uint)a.X >= (uint)n || a.Y >= n) return Truth.Unknown;
                if (a.IsConst)
                {
                    if (!AddConst(a.X, a.Op, a.Num, lo, hi)) return Truth.Unknown;
                    continue;
                }
                if (a.Den <= 0 || a.Num < 0) return Truth.Unknown;          // outside the monotone fragment
                if (a.Num == 0)
                {
                    if (!AddConst(a.X, a.Op, 0, lo, hi)) return Truth.Unknown;   // Den*X op 0  is  X op 0
                    continue;
                }
                if (a.X == a.Y)
                {
                    // (Den - Num) * X op 0
                    long k = a.Den - a.Num;
                    if (k == 0)
                    {
                        if (a.Op == Rel.Lt || a.Op == Rel.Gt) return Truth.False;   // 0 < 0
                        continue;                                                    // 0 <= 0, 0 == 0
                    }
                    Rel op = k > 0 ? a.Op : Flip(a.Op);
                    if (!AddConst(a.X, op, 0, lo, hi)) return Truth.Unknown;
                    continue;
                }
                switch (a.Op)
                {
                    case Rel.Le: AddMono(cons, a.X, a.Den, a.Y, a.Num, 0); break;
                    case Rel.Lt: AddMono(cons, a.X, a.Den, a.Y, a.Num, -1); break;
                    case Rel.Ge: AddMono(cons, a.Y, a.Num, a.X, a.Den, 0); break;
                    case Rel.Gt: AddMono(cons, a.Y, a.Num, a.X, a.Den, -1); break;
                    case Rel.Eq:
                        AddMono(cons, a.X, a.Den, a.Y, a.Num, 0);
                        AddMono(cons, a.Y, a.Num, a.X, a.Den, 0);
                        break;
                    default: return Truth.Unknown;
                }
            }
            for (int v = 0; v < n; v++) if (lo[v] > hi[v]) return Truth.False;

            // 2. Close cycles by composing constraints through a shared variable:
            //      a1*X - b1*Y <= c1   and   a2*Y - b2*Z <= c2    give    a1*a2*X - b1*b2*Z <= a2*c1 + b1*c2
            //    When Z is X this is a bound on X alone (or a plain contradiction). It is what settles
            //    "A below 20% of B and A above 50% of B" without a long descent.
            for (int round = 0; round < n && cons.Count < MaxConstraints; round++)
            {
                int before = cons.Count;
                bool tightened = false;
                for (int i = 0; i < before && cons.Count < MaxConstraints; i++)
                {
                    for (int j = 0; j < before && cons.Count < MaxConstraints; j++)
                    {
                        Mono p = cons[i], q = cons[j];
                        if (p.Y != q.X) continue;
                        BigInteger a = p.A * q.A, b = p.B * q.B, c = q.A * p.C + p.B * q.C;
                        if (q.Y != p.X) { if (AddMono(cons, p.X, a, q.Y, b, c)) tightened = true; continue; }
                        BigInteger k = a - b;                 // k * X <= c
                        if (k.IsZero) { if (c.Sign < 0) return Truth.False; continue; }
                        if (k.Sign > 0)
                        {
                            BigInteger bound = FloorDiv(c, k);
                            if (bound < hi[p.X]) { hi[p.X] = bound; tightened = true; }
                        }
                        else
                        {
                            BigInteger bound = CeilDiv(c, k);
                            if (bound > lo[p.X]) { lo[p.X] = bound; tightened = true; }
                        }
                        if (lo[p.X] > hi[p.X]) return Truth.False;
                    }
                }
                if (!tightened) break;
            }

            // 3. Push bounds until nothing moves. Upper bounds only go down, lower bounds only go up.
            int steps = 0;
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < cons.Count; i++)
                {
                    Mono m = cons[i];
                    BigInteger up = FloorDiv(m.C + m.B * hi[m.Y], m.A);       // X <= (c + b*Y) / a
                    if (up < hi[m.X]) { hi[m.X] = up; changed = true; }
                    BigInteger down = CeilDiv(m.A * lo[m.X] - m.C, m.B);      // Y >= (a*X - c) / b
                    if (down > lo[m.Y]) { lo[m.Y] = down; changed = true; }
                    if (lo[m.X] > hi[m.X] || lo[m.Y] > hi[m.Y]) return Truth.False;
                }
                if (++steps > budget) return Truth.Unknown;
            }

            // 4. Stable: the greatest point satisfies every constraint.
            witness = new long[n];
            for (int v = 0; v < n; v++) witness[v] = (long)hi[v];
            return Truth.True;
        }

        static Rel Flip(Rel op)
        {
            switch (op)
            {
                case Rel.Lt: return Rel.Gt;
                case Rel.Le: return Rel.Ge;
                case Rel.Gt: return Rel.Lt;
                case Rel.Ge: return Rel.Le;
                default: return op;
            }
        }

        static bool AddConst(int x, Rel op, BigInteger c, BigInteger[] lo, BigInteger[] hi)
        {
            switch (op)
            {
                case Rel.Le: if (c < hi[x]) hi[x] = c; return true;
                case Rel.Lt: if (c - 1 < hi[x]) hi[x] = c - 1; return true;
                case Rel.Ge: if (c > lo[x]) lo[x] = c; return true;
                case Rel.Gt: if (c + 1 > lo[x]) lo[x] = c + 1; return true;
                case Rel.Eq:
                    if (c < hi[x]) hi[x] = c;
                    if (c > lo[x]) lo[x] = c;
                    return true;
                default: return false;
            }
        }

        /// <summary>
        /// Adds a*X - b*Y &lt;= c, reduced by gcd(a, b), keeping only the tightest c for the same (X, a, Y, b).
        /// True when the system changed.
        /// </summary>
        static bool AddMono(List<Mono> cons, int x, BigInteger a, int y, BigInteger b, BigInteger c)
        {
            BigInteger g = BigInteger.GreatestCommonDivisor(a, b);
            if (!g.IsOne) { a /= g; b /= g; c = FloorDiv(c, g); }   // the left side is a multiple of g
            for (int i = 0; i < cons.Count; i++)
            {
                Mono m = cons[i];
                if (m.X != x || m.Y != y || m.A != a || m.B != b) continue;
                if (c >= m.C) return false;
                m.C = c;
                cons[i] = m;
                return true;
            }
            Mono added;
            added.X = x; added.Y = y; added.A = a; added.B = b; added.C = c;
            cons.Add(added);
            return true;
        }
    }
}
