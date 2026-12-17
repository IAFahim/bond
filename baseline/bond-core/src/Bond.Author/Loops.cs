using System;
using System.Collections.Generic;

namespace Bond.Author
{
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
        Fast = 0,
        Slow = 1,
        Bounded = 2,
    }

    public sealed class Loop
    {
        public LoopKind Kind;
        public int[] Path;
    }

    public sealed class LoopReport
    {
        public readonly List<Loop> Loops = new List<Loop>();

        public int LongestChain;

        public bool CapNeverCuts(int maxDepth) { return LongestChain >= 0 && LongestChain <= maxDepth; }
    }

    public static unsafe class Loops
    {
        public static uint[] CausedEdges(IReadOnlyList<Cause> causes)
        {
            var keys = new SortedSet<uint>();
            foreach (Cause c in causes) keys.Add(Reactors.KeyOf(c.Kind, c.Id));
            uint[] sorted = new uint[keys.Count];
            keys.CopyTo(sorted);
            return sorted;
        }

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

        public static LoopReport Check(ReactorDef[] rules, ref BondTables tables, int depthFrames = 4)
        {
            int n = rules.Length;
            byte[][] arc = new byte[n][];
            for (int i = 0; i < n; i++)
            {
                arc[i] = new byte[n];
                for (int j = 0; j < n; j++)
                {
                    if (RuleForm.Feeds(ref rules[i], ref rules[j], ref tables, depthFrames)) arc[i][j] = 2;
                    else if (RuleForm.FeedsLater(ref rules[i], ref rules[j], ref tables, depthFrames)) arc[i][j] = 1;
                }
            }
            bool[] once = new bool[n];
            for (int i = 0; i < n; i++) once[i] = (rules[i].Flags & ReactorFlags.Once) != 0;

            LoopReport report = new LoopReport();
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

        static int LongestPath(byte[][] arc, int n, byte minKind)
        {
            int[] length = new int[n];
            int[] state = new int[n];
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
