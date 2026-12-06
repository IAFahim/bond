using System;
using System.Collections.Generic;

namespace Bond.Author
{
    /// <summary>
    /// One row of the pack's cause list: "an op of this verb can raise this edge on its target".
    /// AtClose: the edge comes when the verb's grant ends (invisibility ends when the grant is closed).
    /// The generator derives these rows from the pack: which events read a value the verb writes. A missing
    /// row is the one mistake that matters, so when in doubt add the row.
    /// </summary>
    public readonly struct Cause
    {
        public readonly ushort Verb;
        public readonly EdgeKind Kind;
        public readonly ushort Id;
        public readonly bool AtClose;

        public Cause(ushort verb, EdgeKind kind, ushort id, bool atClose = false) { Verb = verb; Kind = kind; Id = id; AtClose = atClose; }
    }

    public enum LoopKind
    {
        Fast = 0,      // every hop happens at once: it runs until the depth cap cuts it. Almost always a mistake.
        Slow = 1,      // a hop waits for a timed effect to end: it repeats for ever, at that pace. Sometimes wanted.
        Bounded = 2,   // every way round passes through a ONCE rule, so it ends by itself
    }

    public sealed class Loop
    {
        public LoopKind Kind;
        public int[] Path;     // rule indexes: Path[0] feeds Path[1] ... and the last one feeds Path[0]
    }

    public sealed class LoopReport
    {
        public readonly List<Loop> Loops = new List<Loop>();

        /// <summary>
        /// The most fires one chain can have, counting the hops the depth cap follows. -1 when such hops
        /// form a loop (with or without a ONCE rule in it). A slow loop does not count here: each of its
        /// rounds is a new chain.
        /// </summary>
        public int LongestChain;

        /// <summary>
        /// True when the run-time depth cap can never cut a fire of these rules: there is no loop and no
        /// chain is longer than the cap. Then the cap is only a safety net, and the rules behave exactly
        /// as written.
        /// </summary>
        public bool CapNeverCuts(int maxDepth) { return LongestChain >= 0 && LongestChain <= maxDepth; }
    }

    /// <summary>
    /// Can a set of rules feed itself? Rules are nodes; "a fire of A can lead to a fire of B" is an arc
    /// (RuleForm.Feeds: the same hop the depth cap follows at run time). A loop is a cycle. Finding all
    /// cycles is a strongly-connected-components pass (Tarjan), linear in rules plus arcs.
    ///
    /// What it proves: every chain of fires the run time can count is a path in this graph. So no cycle and
    /// a longest path of N means no chain is ever longer than N fires. It cannot miss a loop as long as the
    /// cause list has no missing row. It can report a loop that never happens in play, because it does not
    /// look at conditions ("A feeds B" may need a state that never occurs). That is the safe direction.
    /// </summary>
    public static unsafe class Loops
    {
        /// <summary>
        /// The edges of the cause list as sorted keys: the data for BondTables.CausedEdges. Put it in
        /// memory that lives as long as the tables, and set it before the Bond is created.
        /// </summary>
        public static uint[] CausedEdges(IReadOnlyList<Cause> causes)
        {
            var keys = new SortedSet<uint>();
            foreach (Cause c in causes) keys.Add(Reactors.KeyOf(c.Kind, c.Id));
            uint[] sorted = new uint[keys.Count];
            keys.CopyTo(sorted);
            return sorted;
        }

        /// <summary>
        /// Writes VerbRow.Causes and VerbRow.CausesAtClose for every verb and marks them as known. A Revoke
        /// verb gets, as immediate causes, the close causes of what it revokes; Undo and RevokeAll get every
        /// close cause. The edge classes are those of CausedEdges for the same list.
        /// </summary>
        public static void Fill(VerbRow* verbs, int verbCount, IReadOnlyList<Cause> causes)
        {
            ulong[] now = new ulong[verbCount], close = new ulong[verbCount];
            ulong anyClose = 0;
            uint[] keys = CausedEdges(causes);
            foreach (Cause c in causes)
            {
                if (c.Verb >= verbCount) throw new ArgumentException("cause row names verb " + c.Verb + ", which is not in the table");
                ulong bit = 1UL << (Array.BinarySearch(keys, Reactors.KeyOf(c.Kind, c.Id)) & 63);
                if (c.AtClose) { close[c.Verb] |= bit; anyClose |= bit; } else now[c.Verb] |= bit;
            }
            for (int v = 0; v < verbCount; v++)
            {
                ulong mask = now[v];
                switch (verbs[v].Recipe)
                {
                    case Recipe.Revoke:
                        mask |= verbs[v].RevokesVerb == BondIds.AnyVerb ? anyClose : verbs[v].RevokesVerb < verbCount ? close[verbs[v].RevokesVerb] : ulong.MaxValue;
                        break;
                    case Recipe.Undo:
                    case Recipe.RevokeAll:
                        mask |= anyClose;
                        break;
                }
                verbs[v].Causes = mask;
                verbs[v].CausesAtClose = close[v];
                verbs[v].Flags |= VerbFlags.CausesKnown;
            }
        }

        /// <summary>depthFrames: BondConfig.DepthFrames of the game (4 by default).</summary>
        public static unsafe LoopReport Check(ReactorDef[] rules, ref BondTables tables, int depthFrames = 4)
        {
            int n = rules.Length;
            LoopReport report = new LoopReport();
            if (n == 0) return report;

            ulong[] trigArr = n > 1024 ? new ulong[n] : null;
            ulong[] saArr = n > 1024 ? new ulong[n] : null;
            ulong[] ssArr = n > 1024 ? new ulong[n] : null;
            ulong[] laArr = n > 1024 ? new ulong[n] : null;
            ulong[] lsArr = n > 1024 ? new ulong[n] : null;
            ulong[] allArr = n > 1024 ? new ulong[n] : null;
            byte[] wildArr = n > 1024 ? new byte[n] : null;
            byte[] clsArr = n > 1024 ? new byte[n] : null;
            uint[] argArr = n > 1024 ? new uint[n] : null;

            ulong* trig = stackalloc ulong[n <= 1024 ? n : 0];
            ulong* soonAny = stackalloc ulong[n <= 1024 ? n : 0];
            ulong* soonSame = stackalloc ulong[n <= 1024 ? n : 0];
            ulong* laterAny = stackalloc ulong[n <= 1024 ? n : 0];
            ulong* laterSame = stackalloc ulong[n <= 1024 ? n : 0];
            ulong* allMask = stackalloc ulong[n <= 1024 ? n : 0];
            byte* wild = stackalloc byte[n <= 1024 ? n : 0];
            byte* cls = stackalloc byte[n <= 1024 ? n : 0];
            uint* arg = stackalloc uint[n <= 1024 ? n : 0];

            fixed (ulong* pTrig = trigArr, pSa = saArr, pSs = ssArr, pLa = laArr, pLs = lsArr, pAll = allArr)
            fixed (byte* pWild = wildArr, pCls = clsArr)
            fixed (uint* pArg = argArr)
            fixed (ReactorDef* rp = rules)
            {
                if (n > 1024)
                {
                    trig = pTrig; soonAny = pSa; soonSame = pSs;
                    laterAny = pLa; laterSame = pLs; allMask = pAll;
                    wild = pWild; cls = pCls; arg = pArg;
                }
                for (int i = 0; i < n; i++)
                {
                    ReactorDef* a = rp + i;
                    trig[i] = RuleForm.EdgeBit(ref tables, a->Edge, a->EdgeId);
                    cls[i] = (byte)a->Class;
                    arg[i] = a->ClassArg;
                    ulong sa = 0, ss = 0, la = 0, ls = 0;
                    byte w = 0;
                    bool held = (a->Flags & ReactorFlags.Held) != 0;
                    Effect* fx = &a->E0;
                    for (int e = 0; e < a->EffectCount; e++)
                    {
                        ulong cs = RuleForm.CausesOf(ref tables, ref fx[e], depthFrames, true, held);
                        ulong cl = RuleForm.CausesOf(ref tables, ref fx[e], depthFrames, false, held);
                        if (fx[e].To == EffectTo.Self)
                        {
                            ss |= cs; ls |= cl;
                            if (cs == ulong.MaxValue) w |= 2;
                            if (cl == ulong.MaxValue) w |= 8;
                        }
                        else
                        {
                            sa |= cs; la |= cl;
                            if (cs == ulong.MaxValue) w |= 1;
                            if (cl == ulong.MaxValue) w |= 4;
                        }
                    }
                    soonAny[i] = sa;
                    soonSame[i] = ss;
                    laterAny[i] = la;
                    laterSame[i] = ls;
                    allMask[i] = sa | ss | la | ls;
                    wild[i] = w;
                }

                // arc[i][j]: 0 none, 1 only later (a timed effect ends), 2 at once (the hop the depth cap follows)
                byte[][] arc = new byte[n][];
                for (int i = 0; i < n; i++)
                {
                    byte[] row = new byte[n];
                    arc[i] = row;
                    ulong am = allMask[i];
                    byte wi = wild[i];
                    if (am == 0 && wi == 0) continue;
                    ulong sa = soonAny[i], ss = soonSame[i], la = laterAny[i], ls = laterSame[i];
                    byte ci = cls[i];
                    uint ai = arg[i];
                    for (int j = 0; j < n; j++)
                    {
                        ulong tj = trig[j];
                        if (wi == 0 && (am & tj) == 0) continue;
                        bool apart = (ci == (byte)ClassKind.Unit && cls[j] == (byte)ClassKind.Unit && ai != arg[j])
                                  || (ci == (byte)ClassKind.Template && cls[j] == (byte)ClassKind.Template && ai != arg[j]);
                        if ((wi & 1) != 0 || (sa & tj) != 0 || (!apart && ((wi & 2) != 0 || (ss & tj) != 0))) row[j] = 2;
                        else if ((wi & 4) != 0 || (la & tj) != 0 || (!apart && ((wi & 8) != 0 || (ls & tj) != 0))) row[j] = 1;
                    }
                }
                bool[] once = new bool[n];
                for (int i = 0; i < n; i++) once[i] = (rp[i].Flags & ReactorFlags.Once) != 0;

                List<int[]> components = Components(arc, n);
                bool fastKnot = false;
                foreach (int[] component in components)
                {
                    if (component.Length == 1 && arc[component[0]][component[0]] == 0) continue;
                    bool[] inside = new bool[n];
                    foreach (int v in component) inside[v] = true;
                    if (ShortestCycle(arc, n, inside, null, 2) != null) fastKnot = true;
                    int[] path = ShortestCycle(arc, n, inside, once, 2);
                    LoopKind kind = LoopKind.Fast;
                    if (path == null) { path = ShortestCycle(arc, n, inside, once, 1); kind = LoopKind.Slow; }
                    if (path == null) { path = ShortestCycle(arc, n, inside, null, 1); kind = LoopKind.Bounded; }
                    report.Loops.Add(new Loop { Kind = kind, Path = path });
                }
                report.LongestChain = fastKnot ? -1 : LongestPath(arc, n, 2);
                return report;
            }
        }

        /// <summary>Tarjan's strongly connected components, without recursion.</summary>
        static List<int[]> Components(byte[][] arc, int n)
        {
            var result = new List<int[]>();
            int[] index = new int[n], low = new int[n], next = new int[n];
            bool[] onStack = new bool[n];
            var stack = new Stack<int>();
            var work = new Stack<int>();
            int counter = 0;
            for (int i = 0; i < n; i++) index[i] = -1;
            for (int root = 0; root < n; root++)
            {
                if (index[root] >= 0) continue;
                work.Push(root);
                while (work.Count > 0)
                {
                    int v = work.Peek();
                    if (index[v] < 0) { index[v] = low[v] = counter++; stack.Push(v); onStack[v] = true; next[v] = 0; }
                    bool descended = false;
                    while (next[v] < n)
                    {
                        int w = next[v]++;
                        if (arc[v][w] == 0) continue;
                        if (index[w] < 0) { work.Push(w); descended = true; break; }
                        if (onStack[w] && index[w] < low[v]) low[v] = index[w];
                    }
                    if (descended) continue;
                    work.Pop();
                    if (work.Count > 0 && low[v] < low[work.Peek()]) low[work.Peek()] = low[v];
                    if (low[v] != index[v]) continue;
                    var members = new List<int>();
                    int m;
                    do { m = stack.Pop(); onStack[m] = false; members.Add(m); } while (m != v);
                    members.Sort();
                    result.Add(members.ToArray());
                }
            }
            return result;
        }

        /// <summary>The shortest cycle inside a component that uses only arcs of at least minKind and skips the nodes in skip.</summary>
        static int[] ShortestCycle(byte[][] arc, int n, bool[] inside, bool[] skip, byte minKind)
        {
            int[] best = null;
            int[] from = new int[n];
            var queue = new Queue<int>();
            for (int start = 0; start < n; start++)
            {
                if (!inside[start] || (skip != null && skip[start])) continue;
                for (int i = 0; i < n; i++) from[i] = -1;
                queue.Clear();
                queue.Enqueue(start);
                int last = -1;
                while (queue.Count > 0 && last < 0)
                {
                    int v = queue.Dequeue();
                    for (int w = 0; w < n; w++)
                    {
                        if (arc[v][w] < minKind || !inside[w] || (skip != null && skip[w])) continue;
                        if (w == start) { last = v; break; }
                        if (from[w] >= 0) continue;
                        from[w] = v;
                        queue.Enqueue(w);
                    }
                }
                if (last < 0) continue;
                var path = new List<int>();
                for (int v = last; v != start; v = from[v]) path.Add(v);
                path.Add(start);
                path.Reverse();
                if (best == null || path.Count < best.Length) best = path.ToArray();
            }
            return best;
        }

        /// <summary>Longest path over arcs of at least minKind, counted in nodes. Those arcs must have no cycle.</summary>
        static int LongestPath(byte[][] arc, int n, byte minKind)
        {
            int[] length = new int[n];
            int[] state = new int[n];     // 0 new, 1 open, 2 done
            int best = 0;
            var work = new Stack<int>();
            for (int root = 0; root < n; root++)
            {
                if (state[root] != 0) continue;
                work.Push(root);
                while (work.Count > 0)
                {
                    int v = work.Peek();
                    if (state[v] == 0) state[v] = 1;
                    bool descended = false;
                    for (int w = 0; w < n; w++)
                    {
                        if (arc[v][w] < minKind || state[w] != 0) continue;
                        work.Push(w); descended = true; break;
                    }
                    if (descended) continue;
                    int longest = 0;
                    for (int w = 0; w < n; w++) if (arc[v][w] >= minKind && length[w] > longest) longest = length[w];
                    length[v] = longest + 1;
                    state[v] = 2;
                    if (length[v] > best) best = length[v];
                    work.Pop();
                }
            }
            return best;
        }
    }
}
