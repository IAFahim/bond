using System;
using System.Collections.Generic;
using System.Numerics;

namespace Bond.Author
{
    /// <summary>
    /// The variables a set of rules looks at: one per value lane, one per event level (0 or 1), one for
    /// "which template" and one for "which unit". Give it the pack's floor and ceiling per lane when you
    /// have them: the checks get sharper ("Health below 0" can then never be true).
    /// </summary>
    public sealed class RuleVars
    {
        readonly Dictionary<int, int> lanes = new Dictionary<int, int>();
        readonly Dictionary<int, int> events = new Dictionary<int, int>();
        readonly List<long> lo = new List<long>(), hi = new List<long>();
        int template = -1, unit = -1;

        /// <summary>Optional: the range of a lane. Null, or a null answer, means the whole int range.</summary>
        public Func<ushort, (long lo, long hi)?> LaneRange;

        public int Count { get { return lo.Count; } }

        int Add(long min, long max) { lo.Add(min); hi.Add(max); return lo.Count - 1; }

        public int Lane(ushort lane)
        {
            int v;
            if (lanes.TryGetValue(lane, out v)) return v;
            (long lo, long hi)? range = LaneRange == null ? null : LaneRange(lane);
            v = range.HasValue ? Add(range.Value.lo, range.Value.hi) : Add(int.MinValue, int.MaxValue);
            lanes[lane] = v;
            return v;
        }

        public int Event(ushort eventId)
        {
            int v;
            if (!events.TryGetValue(eventId, out v)) events[eventId] = v = Add(0, 1);
            return v;
        }

        public int Template() { if (template < 0) template = Add(int.MinValue, int.MaxValue); return template; }

        public int Unit() { if (unit < 0) unit = Add(0, uint.MaxValue - 1); return unit; }

        public bool HasLane(ushort lane, out int variable) { return lanes.TryGetValue(lane, out variable); }
        public bool HasEvent(ushort eventId, out int variable) { return events.TryGetValue(eventId, out variable); }
        public int TemplateVar { get { return template; } }
        public int UnitVar { get { return unit; } }

        public Domain Domain()
        {
            Domain d = new Domain(lo.Count);
            for (int i = 0; i < lo.Count; i++) d.Set(i, lo[i], hi[i]);
            return d;
        }
    }

    public enum RuleRelation
    {
        Unrelated = 0,          // different triggers: they never meet
        Same = 1,               // they fire in exactly the same states
        FirstInsideSecond = 2,  // whenever the first fires, the second fires too
        SecondInsideFirst = 3,
        Overlap = 4,            // some state fires both
        Disjoint = 5,           // no state fires both
        Unknown = 6,
    }

    /// <summary>One generated test case: a state, and whether the rule must fire in it.</summary>
    public sealed class Scenario
    {
        public long[] Values;   // indexed like RuleVars
        public bool Fires;

        /// <summary>
        /// The condition this case is about (0-based; the "who" part comes first when there is one), or -1
        /// for the plain case where everything holds. A case that fires sits just inside that condition; a
        /// case that does not sits just outside it, with every other condition still true.
        /// </summary>
        public int Condition;
    }

    /// <summary>
    /// Checks on whole rules, at authoring time: can it ever fire, how do two rules relate, and test cases
    /// made from the rule itself.
    ///
    /// The test cases follow the standard for safety software (MC/DC), at the boundaries: one state where
    /// every condition holds, and for each condition a pair: the state just outside it (only that condition
    /// fails, so the rule must not fire) and the state just inside it (the rule must fire). "Below 20%" on
    /// a MaxHealth of 100000 gives 20000 and 19999. A wrong "below" for "at most" cannot pass both. A
    /// condition for which no outside state exists never decides anything: the others already imply it,
    /// and the designer is told.
    /// </summary>
    public static unsafe class RuleChecks
    {
        static Rel RelOf(Cmp op) { return (Rel)(int)op; }

        /// <summary>Who and if, as atoms. The definition is put into canonical form first (a copy).</summary>
        public static List<Atom> Atoms(ReactorDef d, RuleVars vars, out bool neverTrue)
        {
            var atoms = new List<Atom>();
            neverTrue = RuleForm.Canonical(ref d) == RuleReason.NeverTrue;
            switch (d.Class)
            {
                case ClassKind.Unit: atoms.Add(Atom.Const(vars.Unit(), Rel.Eq, d.ClassArg)); break;
                case ClassKind.Template: atoms.Add(Atom.Const(vars.Template(), Rel.Eq, (int)d.ClassArg)); break;
                case ClassKind.Holds: atoms.Add(Atom.Const(vars.Lane((ushort)d.ClassArg), Rel.Gt, 0)); break;
            }
            Cond* c = &d.C0;
            for (int i = 0; i < d.CondCount; i++)
            {
                switch (c[i].Form)
                {
                    case CondForm.ValueConst: atoms.Add(Atom.Const(vars.Lane(c[i].A), RelOf(c[i].Op), c[i].Num)); break;
                    case CondForm.ValueRatio: atoms.Add(Atom.Ratio(vars.Lane(c[i].A), RelOf(c[i].Op), c[i].Num, c[i].Den, vars.Lane(c[i].B))); break;
                    default: atoms.Add(Atom.Const(vars.Event(c[i].A), Rel.Eq, c[i].Num != 0 ? 1 : 0)); break;
                }
            }
            return atoms;
        }

        /// <summary>Is there any state in which this rule fires? On True, witness is one.</summary>
        public static Truth CanFire(ReactorDef d, RuleVars vars, out long[] witness)
        {
            witness = null;
            bool never;
            List<Atom> atoms = Atoms(d, vars, out never);
            if (never) return Truth.False;
            return Conditions.Satisfiable(atoms, vars.Domain(), out witness);
        }

        /// <summary>How two rules relate. "Same" here is about when they fire, not about what they do.</summary>
        public static RuleRelation Relate(ReactorDef a, ReactorDef b, RuleVars vars)
        {
            if (a.Edge != b.Edge || a.EdgeId != b.EdgeId) return RuleRelation.Unrelated;
            bool neverA, neverB;
            List<Atom> x = Atoms(a, vars, out neverA), y = Atoms(b, vars, out neverB);
            if (neverA || neverB) return RuleRelation.Disjoint;
            Domain domain = vars.Domain();
            Truth both = Conditions.Overlap(x, y, domain);
            if (both == Truth.False) return RuleRelation.Disjoint;
            Truth xInY = Conditions.Implies(x, y, domain), yInX = Conditions.Implies(y, x, domain);
            if (xInY == Truth.True && yInX == Truth.True) return RuleRelation.Same;
            if (xInY == Truth.True) return RuleRelation.FirstInsideSecond;
            if (yInX == Truth.True) return RuleRelation.SecondInsideFirst;
            if (both == Truth.True && xInY == Truth.False && yInX == Truth.False) return RuleRelation.Overlap;
            return both == Truth.True ? RuleRelation.Overlap : RuleRelation.Unknown;
        }

        /// <summary>
        /// Test cases made from the rule. idle lists the conditions that never decide (the others imply
        /// them); unknown counts the cases the solver could not settle. An empty list with canFire False
        /// means the rule can never fire at all.
        /// </summary>
        public static List<Scenario> Scenarios(ReactorDef d, RuleVars vars, out Truth canFire, out List<int> idle, out int unknown)
        {
            var list = new List<Scenario>();
            idle = new List<int>();
            unknown = 0;
            bool never;
            List<Atom> atoms = Atoms(d, vars, out never);
            Domain domain = vars.Domain();
            long[] witness = null;
            canFire = never ? Truth.False : Conditions.Satisfiable(atoms, domain, out witness);
            if (canFire != Truth.True) return list;
            list.Add(new Scenario { Values = witness, Fires = true, Condition = -1 });

            var probe = new List<Atom>(atoms.Count);
            for (int i = 0; i < atoms.Count; i++)
            {
                // First choice: change one value of the plain case, as little as possible.
                long[] outside = Step(atoms, domain, witness, i, atoms[i].X, false);
                if (outside == null && !atoms[i].IsConst) outside = Step(atoms, domain, witness, i, atoms[i].Y, false);
                if (outside != null)
                {
                    int moved = outside[atoms[i].X] != witness[atoms[i].X] ? atoms[i].X : atoms[i].Y;
                    long[] inside = Step(atoms, domain, outside, i, moved, true);
                    if (inside != null) list.Add(new Scenario { Values = inside, Fires = true, Condition = i });
                    list.Add(new Scenario { Values = outside, Fires = false, Condition = i });
                    continue;
                }
                // Otherwise any state where only this condition fails, from the solver.
                probe.Clear();
                for (int k = 0; k < atoms.Count; k++) probe.Add(k == i ? atoms[k].Negate() : atoms[k]);
                long[] other;
                Truth t = Conditions.Satisfiable(probe, domain, out other);
                if (t == Truth.True) list.Add(new Scenario { Values = other, Fires = false, Condition = i });
                else if (t == Truth.False) idle.Add(i);
                else unknown++;
            }
            return list;
        }

        static BigInteger FloorDiv(BigInteger p, BigInteger q)
        {
            BigInteger r;
            BigInteger d = BigInteger.DivRem(p, q, out r);
            return r != 0 && (r < 0) != (q < 0) ? d - 1 : d;
        }

        /// <summary>
        /// From a state, changes only one variable to the nearest value where condition i is false (or, with
        /// wantAll, true) and every other condition is true. With the other values fixed, each condition
        /// switches at one threshold, so only the values around those thresholds need to be tried.
        /// </summary>
        static long[] Step(List<Atom> atoms, Domain domain, long[] from, int i, int variable, bool wantAll)
        {
            var candidates = new List<BigInteger> { domain.Lo[variable], domain.Hi[variable] };
            foreach (Atom a in atoms)
            {
                BigInteger threshold;
                if (a.IsConst) { if (a.X != variable) continue; threshold = a.Num; }
                else if (a.X == variable && a.Y == variable) threshold = 0;
                else if (a.X == variable) threshold = FloorDiv((BigInteger)a.Num * from[a.Y], a.Den);
                else if (a.Y == variable && a.Num != 0) threshold = FloorDiv((BigInteger)a.Den * from[a.X], a.Num);
                else continue;
                for (int k = -1; k <= 2; k++) candidates.Add(threshold + k);
            }

            long[] values = (long[])from.Clone();
            bool found = false;
            long best = 0;
            foreach (BigInteger c in candidates)
            {
                if (c < domain.Lo[variable] || c > domain.Hi[variable]) continue;
                values[variable] = (long)c;
                bool ok = true;
                for (int k = 0; k < atoms.Count && ok; k++) ok = atoms[k].Eval(values) == (wantAll || k != i);
                if (!ok) continue;
                long distance = Math.Abs((long)c - from[variable]), bestDistance = Math.Abs(best - from[variable]);
                if (!found || distance < bestDistance || (distance == bestDistance && (long)c < best)) { best = (long)c; found = true; }
            }
            if (!found) return null;
            values[variable] = best;
            return values;
        }
    }
}
