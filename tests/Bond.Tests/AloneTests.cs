using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Bond.Tests
{
    static class T
    {
        public static int Checks, Failures;
        static string current = "";
        static int shown;

        public static void Begin(string name) { current = name; shown = 0; }

        public static void Check(bool ok, string what)
        {
            Checks++;
            if (ok) return;
            Failures++;
            if (shown++ < 5) Console.WriteLine("    FAIL [" + current + "] " + what);
        }

        public static void Equal<TValue>(TValue expected, TValue actual, string what)
        {
            Check(EqualityComparer<TValue>.Default.Equals(expected, actual), what + ": expected " + expected + ", got " + actual);
        }
    }

    static unsafe class AloneTests
    {

        sealed class SlowJournal
        {
            public readonly int Capacity, Window, KeepBack, MaxWeight;
            public uint Base, Current;
            public int Used;
            public readonly Dictionary<uint, List<(BondOp op, int weight)>> Frames = new Dictionary<uint, List<(BondOp, int)>>();

            public SlowJournal(int capacity, int window, int keepBack, int maxWeight)
            {
                Capacity = capacity; Window = window; KeepBack = keepBack; MaxWeight = maxWeight;
            }

            public JournalAdd Add(BondOp[] ops, int[] weights)
            {
                if (ops.Length < 1 || ops.Length > 256) return JournalAdd.Invalid;
                long weight = 0;
                for (int i = 0; i < ops.Length; i++)
                {
                    if (ops[i].Frame != ops[0].Frame || ops[i].Issuer != ops[0].Issuer || ops[i].Seq != ops[0].Seq) return JournalAdd.Invalid;
                    int w = weights == null ? 1 : weights[i];
                    if (w < 0) return JournalAdd.Invalid;
                    weight += w;
                }
                uint frame = ops[0].Frame;
                if (frame < Base) return JournalAdd.TooOld;
                if (frame - Base >= (uint)Window) return JournalAdd.TooFar;
                List<(BondOp op, int weight)> list;
                if (!Frames.TryGetValue(frame, out list)) Frames[frame] = list = new List<(BondOp, int)>();
                if (list.Any(x => x.op.Issuer == ops[0].Issuer && x.op.Seq == ops[0].Seq)) return JournalAdd.Duplicate;
                if (Capacity - Used < ops.Length) return JournalAdd.Full;
                if (list.Sum(x => (long)x.weight) + weight > MaxWeight) return JournalAdd.FrameFull;
                for (int i = 0; i < ops.Length; i++)
                {
                    BondOp op = ops[i];
                    op.Sub = (byte)i;
                    list.Add((op, weights == null ? 1 : weights[i]));
                }
                list.Sort((a, b) => a.op.Key.CompareTo(b.op.Key));
                Used += ops.Length;
                return frame < Current ? JournalAdd.OkLate : JournalAdd.Ok;
            }

            public int Advance(uint current)
            {
                Current = current;
                uint newBase = current > (uint)KeepBack ? current - (uint)KeepBack : 0;
                if (newBase <= Base) return 0;
                int gone = 0;
                foreach (uint f in Frames.Keys.Where(f => f < newBase).ToList()) { gone += Frames[f].Count; Frames.Remove(f); }
                Used -= gone;
                Base = newBase;
                return gone;
            }

            public int Truncate(uint from)
            {
                int gone = 0;
                foreach (uint f in Frames.Keys.Where(f => f >= from).ToList()) { gone += Frames[f].Count; Frames.Remove(f); }
                Used -= gone;
                return gone;
            }

            public int Remove(uint frame, ushort issuer, uint seq)
            {
                List<(BondOp op, int weight)> list;
                if (frame < Base || frame - Base >= (uint)Window || !Frames.TryGetValue(frame, out list)) return 0;
                int gone = list.RemoveAll(x => x.op.Issuer == issuer && x.op.Seq == seq);
                Used -= gone;
                return gone;
            }
        }

        struct CountVisitor : IOpVisitor
        {
            public int Count;
            public void Visit(ref BondOp op) { Count++; }
        }

        public static void Journal_matches_slow_form()
        {
            T.Begin("journal vs slow form");
            int[] outcomes = new int[8];
            for (ulong seed = 1; seed <= 6; seed++)
            {
                Rng rng = new Rng(seed);
                int capacity = seed % 2 == 0 ? 12 + rng.Below(20) : 40 + rng.Below(200);
                int window = 16 << rng.Below(3), keepBack = 1 + rng.Below(window - 2), maxWeight = 6 + rng.Below(30);
                Journal fast = Journal.Create(capacity, window, keepBack, maxWeight);
                SlowJournal slow = new SlowJournal(capacity, window, keepBack, maxWeight);
                uint current = 0;
                uint[] nextSeq = new uint[4];
                var known = new List<(uint frame, ushort issuer, uint seq)>();

                for (int step = 0; step < 6000; step++)
                {
                    int action = rng.Below(100);
                    if (action < 72)
                    {
                        ushort issuer = (ushort)rng.Below(4);
                        uint frame = (uint)Math.Max(0, (long)current + rng.Range(-keepBack - 3, window + 2));
                        uint seq;
                        if (known.Count > 0 && rng.Chance(12)) { var k = known[rng.Below(known.Count)]; issuer = k.issuer; seq = k.seq; if (rng.Chance(70)) frame = k.frame; }
                        else seq = rng.Chance(85) ? nextSeq[issuer]++ : (uint)rng.Below(50);
                        int count = rng.Range(1, 5);
                        BondOp[] ops = new BondOp[count];
                        int[] weights = rng.Chance(50) ? null : new int[count];
                        for (int i = 0; i < count; i++)
                        {
                            ops[i].Frame = frame; ops[i].Issuer = issuer; ops[i].Seq = seq;
                            ops[i].Kind = OpKind.Send; ops[i].Target = (uint)rng.Below(1000); ops[i].Amount = rng.Range(-50, 50);
                            if (weights != null) weights[i] = rng.Below(4);
                        }
                        if (rng.Chance(2)) ops[count - 1].Seq ^= 1;
                        JournalAdd a, b = slow.Add(ops, weights);
                        fixed (BondOp* p = ops) fixed (int* w = weights) a = fast.AddCommand(p, count, w);
                        T.Equal(b, a, "add result at step " + step);
                        outcomes[(int)a]++;
                        if (a == JournalAdd.Ok || a == JournalAdd.OkLate) known.Add((frame, issuer, seq));
                    }
                    else if (action < 86)
                    {
                        current += (uint)rng.Range(1, 3);
                        CountVisitor v = default;
                        fast.Advance(current, ref v);
                        T.Equal(slow.Advance(current), v.Count, "evicted count");
                    }
                    else if (action < 92)
                    {
                        uint from = current + (uint)rng.Below(6);
                        CountVisitor v = default;
                        fast.Truncate(from, ref v);
                        T.Equal(slow.Truncate(from), v.Count, "truncated count");
                    }
                    else if (known.Count > 0)
                    {
                        var k = known[rng.Below(known.Count)];
                        CountVisitor v = default;
                        bool removed = fast.RemoveCommand(k.frame, k.issuer, k.seq, ref v);
                        int gone = slow.Remove(k.frame, k.issuer, k.seq);
                        T.Equal(gone, v.Count, "removed count");
                        T.Equal(gone > 0, removed, "removed flag");
                    }

                    if (step % 7 != 0) continue;
                    T.Equal(slow.Used, fast.Used, "used");
                    T.Equal(slow.Base, fast.BaseFrame, "base");
                    for (uint f = slow.Base; f < slow.Base + (uint)window; f++)
                    {
                        List<(BondOp op, int weight)> list;
                        slow.Frames.TryGetValue(f, out list);
                        int n = list == null ? 0 : list.Count, i = 0;
                        T.Equal(n, fast.CountAt(f), "count at frame");
                        T.Equal(list == null ? 0 : list.Sum(x => x.weight), fast.WeightAt(f), "weight at frame");
                        for (int node = fast.First(f); node >= 0; node = fast.Next(node), i++)
                        {
                            if (i >= n) { T.Check(false, "extra op in fast journal"); break; }
                            BondOp x = list[i].op, y = *fast.Op(node);
                            T.Check(new ReadOnlySpan<byte>(&x, sizeof(BondOp)).SequenceEqual(new ReadOnlySpan<byte>(&y, sizeof(BondOp))), "op bytes in canonical order");
                        }
                        T.Equal(n, i, "walk length");
                    }
                }
                fast.Dispose();
            }
            for (int i = 0; i < outcomes.Length; i++)
                T.Check(outcomes[i] > 20, "the test met every outcome often: " + (JournalAdd)i + " " + outcomes[i] + " times");
        }

        struct FreedVisitor : IGrantVisitor
        {
            public int Count;
            public void Freed(ref Grant grant) { Count++; }
        }

        sealed class SlowGrant { public uint Id, Born, End = uint.MaxValue, Expire; }

        public static void Ledger_matches_slow_form()
        {
            T.Begin("ledger vs slow form");
            int* due = stackalloc int[160];
            int refusedFull = 0, refusedDuplicate = 0, rewound = 0, expiredByWheel = 0, purgedTotal = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                Rng rng = new Rng(seed * 77);
                int capacity = 30 + rng.Below(120), keep = 8 + rng.Below(24);
                Ledger fast = Ledger.Create(capacity, 16 << rng.Below(4));
                var slow = new List<SlowGrant>();
                uint nextId = 1, frame = 1, floor = 1;

                for (int step = 0; step < 4000; step++)
                {
                    FreedVisitor freed = default;
                    uint before = frame > (uint)keep ? frame - (uint)keep : 0;
                    fast.Purge(before, ref freed);
                    int purged = slow.RemoveAll(g => g.End != uint.MaxValue && g.End < before);
                    T.Equal(purged, freed.Count, "purged");
                    purgedTotal += purged;
                    if (before > floor) floor = before;

                    int n = fast.Due(frame, due, capacity);
                    var expected = slow.Where(g => g.End == uint.MaxValue && g.Expire == frame).Select(g => g.Id).OrderBy(x => x).ToList();
                    T.Equal(expected.Count, n, "due count");
                    for (int i = 0; i < n && i < expected.Count; i++) T.Equal(expected[i], fast.At(due[i])->Id, "due order by id");
                    for (int i = 0; i < n; i++)
                    {
                        uint id = fast.At(due[i])->Id;
                        T.Check(fast.Close(due[i], frame), "close due");
                        expiredByWheel++;
                        slow.First(g => g.Id == id).End = frame;
                    }

                    int opens = rng.Below(4);
                    for (int i = 0; i < opens; i++)
                    {
                        Grant g = default;
                        g.Id = rng.Chance(5) && slow.Count > 0 ? slow[rng.Below(slow.Count)].Id : nextId++;
                        g.Born = frame;
                        g.Expire = rng.Chance(60) ? frame + (uint)rng.Range(1, 40) : 0;
                        g.Kind = GrantKind.Stat;
                        int entry;
                        bool ok = fast.Open(ref g, out entry);
                        bool should = slow.Count < capacity && slow.All(x => x.Id != g.Id);
                        T.Equal(should, ok, "open");
                        if (!ok && slow.Count >= capacity) refusedFull++;
                        else if (!ok) refusedDuplicate++;
                        if (ok) slow.Add(new SlowGrant { Id = g.Id, Born = frame, Expire = g.Expire });
                    }
                    var live = slow.Where(g => g.End == uint.MaxValue).ToList();
                    int closes = rng.Below(3);
                    for (int i = 0; i < closes && live.Count > 0; i++)
                    {
                        SlowGrant pick = live[rng.Below(live.Count)];
                        if (pick.End != uint.MaxValue) continue;
                        T.Check(fast.Close(fast.Find(pick.Id), frame), "close");
                        pick.End = frame;
                    }

                    T.Equal(slow.Count(g => g.End == uint.MaxValue), fast.LiveCount, "live count");
                    T.Equal(slow.Count, fast.UsedCount, "used count");
                    if (step % 5 == 0)
                    {
                        foreach (SlowGrant g in slow)
                        {
                            int e = fast.Find(g.Id);
                            T.Check(e >= 0, "find");
                            if (e < 0) continue;
                            T.Equal(g.End, fast.At(e)->End, "end frame");
                            T.Equal(g.Born, fast.At(e)->Born, "born frame");
                        }
                        T.Equal(-1, fast.Find(nextId + 5), "find of an unknown id");
                        int walked = 0;
                        for (int e = fast.NextLive(0); e >= 0; e = fast.NextLive(e + 1)) walked++;
                        T.Equal(fast.LiveCount, walked, "live walk");
                    }

                    frame++;

                    if (rng.Chance(6) && frame > floor + 1)
                    {
                        uint to = (uint)rng.Range((int)floor, (int)frame);
                        FreedVisitor dropped = default;
                        fast.Rewind(to, ref dropped);
                        int gone = slow.RemoveAll(g => g.Born >= to);
                        foreach (SlowGrant g in slow) if (g.End != uint.MaxValue && g.End >= to) g.End = uint.MaxValue;
                        T.Equal(gone, dropped.Count, "rewind dropped");
                        T.Equal(slow.Count(g => g.End == uint.MaxValue), fast.LiveCount, "live after rewind");
                        frame = to;
                        rewound++;
                    }
                }
                fast.Dispose();
            }
            T.Check(refusedFull > 20 && refusedDuplicate > 20 && rewound > 100 && expiredByWheel > 1000 && purgedTotal > 1000,
                    "the test met every path often (full " + refusedFull + ", duplicate " + refusedDuplicate + ", rewinds " + rewound
                    + ", expired " + expiredByWheel + ", purged " + purgedTotal + ")");
        }

        public static void NameTable_matches_slow_form()
        {
            T.Begin("name table vs slow form");
            Rng rng = new Rng(4242);
            NameTable fast = NameTable.Create(300);
            var slow = new Dictionary<ulong, HashSet<uint>>();
            int count = 0;
            for (int step = 0; step < 60000; step++)
            {
                ulong hash = (ulong)rng.Below(160) * 0x9E3779B97F4A7C15UL + 1;
                uint slot = (uint)rng.Below(6);
                int action = rng.Below(100);
                if (action < 45)
                {
                    HashSet<uint> set;
                    if (!slow.TryGetValue(hash, out set)) slow[hash] = set = new HashSet<uint>();
                    bool should = count < 300 && !set.Contains(slot);
                    T.Equal(should, fast.Add(hash, slot), "add");
                    if (should) { set.Add(slot); count++; }
                }
                else if (action < 80)
                {
                    HashSet<uint> set;
                    bool should = slow.TryGetValue(hash, out set) && set.Remove(slot);
                    T.Equal(should, fast.Remove(hash, slot), "remove");
                    if (should) count--;
                }
                else
                {
                    HashSet<uint> set;
                    slow.TryGetValue(hash, out set);
                    int n = set == null ? 0 : set.Count;
                    uint found;
                    NameHit hit = fast.Lookup(hash, out found);
                    T.Equal(n == 0 ? NameHit.Missing : n == 1 ? NameHit.Found : NameHit.Ambiguous, hit, "lookup");
                    if (n == 1) T.Equal(set.First(), found, "lookup slot");
                }
                if (step % 97 == 0) T.Equal(count, fast.Count, "count");
            }
            fast.Dispose();

            byte[] a = System.Text.Encoding.UTF8.GetBytes("  Orc   Chieftain "), b = System.Text.Encoding.UTF8.GetBytes("orc chieftain"),
                   c = System.Text.Encoding.UTF8.GetBytes("orc chieftains");
            T.Equal(Hash64.Name(a), Hash64.Name(b), "names are normalized");
            T.Check(Hash64.Name(b) != Hash64.Name(c), "different names differ");
            T.Check(Hash64.Name(ReadOnlySpan<byte>.Empty) != 0, "a name hash is never 0");
        }

        struct ListVisitor : ISlotVisitor
        {
            public List<uint> Slots;
            public void Visit(uint slot) { Slots.Add(slot); }
        }

        public static void ChunkMask_matches_slow_form()
        {
            T.Begin("chunk mask vs slow form");
            Rng rng = new Rng(99);
            const int words = 37, slots = words * 64;
            ulong* a = stackalloc ulong[words], b = stackalloc ulong[words], d = stackalloc ulong[words];
            for (int round = 0; round < 200; round++)
            {
                bool[] sa = new bool[slots], sb = new bool[slots];
                ChunkMask.Clear(a, words); ChunkMask.Clear(b, words);
                int density = rng.Range(1, 90);
                for (uint s = 0; s < slots; s++)
                {
                    if (rng.Chance(density)) { sa[s] = true; ChunkMask.Set(a, s); }
                    if (rng.Chance(50)) { sb[s] = true; ChunkMask.Set(b, s); }
                }
                if (rng.Chance(30)) { int first = rng.Below(words - 3); ChunkMask.SetChunks(a, first, 3); for (int s = first * 64; s < (first + 3) * 64; s++) sa[s] = true; }
                uint probe = (uint)rng.Below(slots);
                T.Equal(sa[probe], ChunkMask.Test(a, probe), "test");
                T.Equal((long)sa.Count(x => x), ChunkMask.Count(a, words), "count");
                T.Equal(sa.Any(x => x), ChunkMask.Any(a, words), "any");

                ChunkMask.And(d, a, b, words);
                for (uint s = 0; s < slots; s += 13) T.Equal(sa[s] && sb[s], ChunkMask.Test(d, s), "and");
                ChunkMask.Or(d, a, b, words);
                for (uint s = 0; s < slots; s += 13) T.Equal(sa[s] || sb[s], ChunkMask.Test(d, s), "or");
                ChunkMask.AndNot(d, a, b, words);
                for (uint s = 0; s < slots; s += 13) T.Equal(sa[s] && !sb[s], ChunkMask.Test(d, s), "and not");

                ListVisitor v; v.Slots = new List<uint>();
                long n = ChunkMask.ForEach(a, words, ref v);
                var expected = Enumerable.Range(0, slots).Where(s => sa[s]).Select(s => (uint)s).ToList();
                T.Equal((long)expected.Count, n, "for each count");
                T.Check(expected.SequenceEqual(v.Slots), "for each visits ascending slots");
            }

            int* lane = stackalloc int[64];
            for (int round = 0; round < 300; round++)
            {
                for (int i = 0; i < 64; i++) lane[i] = rng.Range(-5, 5);
                int rhs = rng.Range(-5, 5);
                for (int op = 0; op <= (int)Cmp.Ne; op++)
                {
                    ulong m = ChunkMask.FromLane(lane, (Cmp)op, rhs);
                    for (int i = 0; i < 64; i++)
                        T.Equal(Reactors.Compare(lane[i], (Cmp)op, rhs), (m >> i & 1) != 0, "lane compare");
                }
            }

            T.Equal(64, Bits.Tzcnt(0), "tzcnt of 0");
            for (int i = 0; i < 64; i++) { T.Equal(i, Bits.Tzcnt(1UL << i | 1UL << 63), "tzcnt"); T.Equal(i + 1, Bits.PopCount((1UL << i) | ((1UL << i) - 1)), "popcount"); }
            T.Equal(1024, Bits.CeilPow2(1000), "ceil pow2");

            MaskStore store = MaskStore.Create(3, words);
            ushort m0 = store.Acquire(), m1 = store.Acquire(), m2 = store.Acquire();
            T.Check(m0 != BondIds.NoMask && m1 != BondIds.NoMask && m2 != BondIds.NoMask, "three masks");
            T.Equal(BondIds.NoMask, store.Acquire(), "pool empty");
            ChunkMask.Set(store.Words(m1), 77);
            store.AddRef(m1); store.Release(m1);
            T.Check(store.IsLive(m1), "still referenced");
            store.Release(m1);
            T.Check(!store.IsLive(m1), "released");
            ushort again = store.Acquire();
            T.Equal(m1, again, "slot reused");
            T.Equal(0L, store.Count(again), "reused mask is cleared");
            store.Dispose();
        }

        struct ArrayReader : IStateReader
        {
            public int[] Values;
            public int Read(uint slot, ushort lane) { return Values[lane]; }
            public bool Level(uint slot, ushort eventId) { return Values[eventId] > 0; }
            public int TemplateOf(uint slot) { return 0; }
        }

        static bool HasArm(Reactors reactors, uint key, int definition, uint grant)
        {
            for (int arm = reactors.FirstArm(key); arm >= 0; arm = reactors.NextArm(arm))
                if (reactors.ArmKey(arm) == key && reactors.ArmDef(arm) == definition && reactors.ArmGrant(arm) == grant)
                    return true;
            return false;
        }

        public static void Reactor_disarm_requires_the_exact_definition_and_grant()
        {
            for (int collision = 0; collision < 2; collision++)
            {
                T.Begin(collision == 0 ? "same edge, different definition" : "different edges, same bucket");
                Reactors reactors = Reactors.Create(3, 4);
                try
                {
                    ReactorDef first = new ReactorDef { Edge = EdgeKind.Input, EdgeId = 1, EffectCount = 1, E0 = new Effect(1, 10) };
                    ReactorDef neighbor = new ReactorDef { Edge = EdgeKind.Input, EdgeId = 1, EffectCount = 1, E0 = new Effect(1, 20) };
                    uint firstKey = Reactors.KeyOf(first.Edge, first.EdgeId);
                    if (collision != 0)
                    {
                        neighbor.Edge = EdgeKind.AreaEnter;
                        neighbor.Flags = ReactorFlags.Held;
                        for (ushort id = 0; id < Reactors.DirectEdgeIds; id++)
                            if ((Hash64.Mix(Reactors.KeyOf(neighbor.Edge, id)) & 7) == (Hash64.Mix(firstKey) & 7))
                            {
                                neighbor.EdgeId = id;
                                break;
                            }
                    }
                    uint neighborKey = Reactors.KeyOf(neighbor.Edge, neighbor.EdgeId);
                    T.Equal(collision == 0, firstKey == neighborKey, "edge relationship");
                    T.Equal(Hash64.Mix(firstKey) & 7, Hash64.Mix(neighborKey) & 7, "same actual arm bucket");
                    int a = reactors.Define(ref first), b = reactors.Define(ref neighbor);
                    T.Check(a >= 0 && b >= 0 && a != b, "two definitions");
                    T.Check(reactors.Arm(a, 101) && reactors.Arm(b, 102), "two live arms");
                    reactors.EnsureHot();
                    bool wrong = reactors.Disarm(b, 101);
                    T.Check(!wrong, "wrong definition must not disarm the neighbor's grant");
                    T.Equal(2, reactors.ArmedCount, "arms survive rejected disarm");
                    T.Check(HasArm(reactors, firstKey, a, 101), "first arm survives");
                    T.Check(HasArm(reactors, neighborKey, b, 102), "neighbor arm survives");
                    T.Check(!reactors.Undefine(b), "armed neighbor definition cannot be reused");
                    if (wrong) continue;

                    T.Check(reactors.Disarm(a, 101), "correct first disarm");
                    T.Check(reactors.Undefine(a), "released definition is reusable");
                    first.E0.Amount = 30;
                    int replacement = reactors.Define(ref first);
                    T.Equal(a, replacement, "reuse released definition ID");
                    T.Check(reactors.Arm(replacement, 103), "replacement arm");
                    T.Check(!reactors.Disarm(replacement, 101), "old grant cannot retire replacement");
                    T.Check(!reactors.Disarm(replacement, 102), "reused definition cannot retire neighbor");
                    T.Check(!reactors.Disarm(b, 103), "neighbor definition cannot retire replacement");
                    T.Equal(2, reactors.ArmedCount, "both arms remain live");
                    T.Check(HasArm(reactors, firstKey, replacement, 103), "replacement identity intact");
                    T.Check(HasArm(reactors, neighborKey, b, 102), "neighbor identity intact");
                    T.Check(reactors.Listens(first.Edge, first.EdgeId) && reactors.Listens(neighbor.Edge, neighbor.EdgeId), "listener masks remain live");
                    if (collision != 0)
                        T.Check(reactors.Listens(EdgeKind.AreaLeave), "held neighbor end listener remains live");
                    reactors.EnsureHot();
                    int firstHot = ((int)first.Edge << 8) + first.EdgeId;
                    int neighborHot = ((int)neighbor.Edge << 8) + neighbor.EdgeId;
                    T.Equal((ushort)(collision == 0 ? 2 : 1), reactors.DirectCountPtr[firstHot], "rebuilt first hot count");
                    T.Equal((ushort)(collision == 0 ? 2 : 1), reactors.DirectCountPtr[neighborHot], "rebuilt neighbor hot count");
                    T.Check(reactors.Disarm(b, 102), "correct neighbor disarm");
                    T.Check(reactors.Undefine(b), "neighbor definition released");
                    T.Check(reactors.Listens(first.Edge, first.EdgeId), "replacement still listens");
                    if (collision != 0)
                        T.Check(!reactors.Listens(EdgeKind.AreaLeave), "held neighbor end listener removed only on its release");
                    T.Check(reactors.Disarm(replacement, 103), "correct replacement disarm");
                    T.Check(reactors.Undefine(replacement), "replacement definition released");
                    T.Equal(0, reactors.ArmedCount, "all arms released");
                    T.Equal((ushort)0, reactors.KindMask, "listener kind mask empty");
                }
                finally { reactors.Dispose(); }
            }
        }

        public static void Reactor_conditions_match_bigint()
        {
            T.Begin("reactor conditions vs BigInteger");
            Rng rng = new Rng(7);
            int[] edge = { int.MinValue, int.MinValue + 1, -1, 0, 1, int.MaxValue - 1, int.MaxValue };
            ArrayReader reader; reader.Values = new int[4];
            for (int i = 0; i < 400000; i++)
            {
                for (int k = 0; k < 4; k++) reader.Values[k] = rng.Chance(40) ? edge[rng.Below(edge.Length)] : (int)rng.Next();
                Cond c = default;
                c.Op = (Cmp)rng.Below(6);
                c.A = (ushort)rng.Below(4);
                c.B = (ushort)rng.Below(4);
                c.Num = rng.Chance(40) ? edge[rng.Below(edge.Length)] : (int)rng.Next();
                c.Den = rng.Chance(40) ? int.MaxValue : rng.Range(1, 10000);
                c.Form = rng.Chance(50) ? CondForm.ValueConst : CondForm.ValueRatio;
                BigInteger left = c.Form == CondForm.ValueConst ? reader.Values[c.A] : (BigInteger)reader.Values[c.A] * c.Den;
                BigInteger right = c.Form == CondForm.ValueConst ? c.Num : (BigInteger)c.Num * reader.Values[c.B];
                bool expected;
                switch (c.Op)
                {
                    case Cmp.Lt: expected = left < right; break;
                    case Cmp.Le: expected = left <= right; break;
                    case Cmp.Gt: expected = left > right; break;
                    case Cmp.Ge: expected = left >= right; break;
                    case Cmp.Eq: expected = left == right; break;
                    default: expected = left != right; break;
                }
                T.Equal(expected, Reactors.Test(ref c, 0, ref reader), "condition");
            }
        }

        public static void Edges_sort_is_stable()
        {
            T.Begin("edge sort");
            Edge* halves = stackalloc Edge[257];
            Edge* work = stackalloc Edge[257];
            for (int split = 1; split < 257; split++)
            {
                for (int i = 0; i < 257; i++)
                    halves[i] = new Edge(EdgeKind.ClipStart, 4, (uint)(i < split ? i : i - split))
                        { Reserved = (byte)(i < split ? 1 : 2) };
                Edges.Sort(halves, 257, work);
                int at = 0;
                for (int slot = 0; slot < 257; slot++)
                {
                    if (slot < split)
                    {
                        Edge left = halves[at++];
                        T.Check(left.Slot == slot && left.Reserved == 1, "left tie first");
                    }
                    if (slot < 257 - split)
                    {
                        Edge right = halves[at++];
                        T.Check(right.Slot == slot && right.Reserved == 2, "right tie second");
                    }
                }
            }
            Rng rng = new Rng(5);
            for (int round = 0; round < 300; round++)
            {
                int n = rng.Below(200);
                Edge[] edges = new Edge[n], scratch = new Edge[n + 1];
                for (int i = 0; i < n; i++)
                    edges[i] = new Edge((EdgeKind)rng.Range(1, 7), (ushort)rng.Below(2), (uint)rng.Below(3), (uint)rng.Below(4))
                        { Reserved = (byte)i };
                Edge[] expected = edges.OrderBy(e => e.Slot).ThenBy(e => e.Kind).ThenBy(e => e.Id).ThenBy(e => e.Other).ToArray();
                fixed (Edge* e = edges) fixed (Edge* s = scratch)
                {
                    Edges.Sort(e, n, s);
                    T.Check(Edges.IsSorted(e, n), "sorted");
                }
                bool same = true;
                for (int i = 0; i < n; i++) same &= Edges.Compare(in edges[i], in expected[i]) == 0 && edges[i].Reserved == expected[i].Reserved;
                T.Check(same, "stable: ties keep their order");
            }
        }

        public static void Numbers_cross_the_boundary_once()
        {
            T.Begin("fixed point boundary");
            int v;
            T.Check(Fixed.PercentToBasisPoints(20, out v) && v == 2000, "20% is 2000 bp");
            T.Check(Fixed.PercentToBasisPoints(12.345, out v) && v == 1235, "half rounds away from zero");
            T.Check(Fixed.PercentToBasisPoints(-12.345, out v) && v == -1235, "negative half rounds away from zero");
            T.Check(!Fixed.TryRound(double.NaN, out v), "NaN is refused");
            T.Check(!Fixed.TryRound(double.PositiveInfinity, out v), "infinity is refused");
            T.Check(!Fixed.TryRound(3e9, out v), "out of int is refused");
            T.Check(Fixed.TryRound(2147483647.4, out v) && v == int.MaxValue, "top of int");
            T.Equal(0, Fixed.ConfidenceToBasisPoints(float.NaN), "NaN confidence is 0");
            T.Equal(10000, Fixed.ConfidenceToBasisPoints(1.5f), "confidence is capped");
            T.Equal(9300, Fixed.ConfidenceToBasisPoints(0.93f), "0.93 is 9300");
            T.Check(Fixed.SecondsToFrames(10, 60, out v) && v == 600, "10 s at 60 fps");
            T.Check(Fixed.SecondsToFrames(0.01, 60, out v) && v == 1, "a short time is at least one frame");
            T.Check(!Fixed.SecondsToFrames(-1, 60, out v), "negative time is refused");
            T.Check(Fixed.SecondsToFrames(8.3, 60, out v) && v == 498, "8.3 s at 60 fps is 498 frames, not 499");
            T.Check(Fixed.SecondsToFrames(2.2, 25, out v) && v == 55, "2.2 s at 25 fps is 55 frames, not 56");
            T.Check(Fixed.SecondsToFrames(8.30001, 60, out v) && v == 499, "a bit more than 498 frames is 499");
            T.Equal(5000, Fixed.ConfidenceToBasisPoints(0.5f), "an exact half");
            byte[] huge = new byte[64];
            fixed (byte* h = huge)
            {
                *(uint*)h = BondWire.Magic;
                *(int*)(h + 8) = int.MaxValue / sizeof(BondOp) + 1;
                *(uint*)(h + 12) = BondWire.Version;
            }
            T.Check(!BondWire.ReadFrame(huge, out _, out _, out _, new Span<BondOp>(new BondOp[4]), out _), "an op count larger than the packet is refused");
            T.Equal(48, sizeof(BondOp), "BondOp is 48 bytes");
            T.Equal(64, sizeof(Grant), "Grant is 64 bytes");
            T.Equal(32, sizeof(BondCommand), "BondCommand is 32 bytes");
            T.Equal(12, sizeof(Edge), "Edge is 12 bytes");
            T.Equal(16, sizeof(Cond), "Cond is 16 bytes");
            T.Equal(16, sizeof(Effect), "Effect is 16 bytes");
        }

        struct SlotRecorder : ISlotVisitor
        {
            public uint* Out;
            public int Count;
            public int Max;
            public void Visit(uint slot)
            {
                if (Count < Max) Out[Count] = slot;
                Count++;
            }
        }

        public static void Host_ports_and_wire_codec()
        {
            T.Begin("host ports and wire codec");
            T.Check(BondPorts.IsTl(BondPorts.TlStart) && BondPorts.IsTl(BondPorts.TlReset), "tl range inclusive");
            T.Check(!BondPorts.IsTl((byte)(BondPorts.TlStart - 1)) && !BondPorts.IsTl(BondPorts.GiPlace), "tl boundaries");
            T.Check(BondPorts.IsGi(BondPorts.GiPlace) && BondPorts.IsGi(BondPorts.GiSetGain), "gi range");
            T.Check(!BondPorts.IsGi(BondPorts.TlReset) && !BondPorts.IsGi(BondPorts.SaPlayClip), "gi boundaries");
            T.Check(BondPorts.IsSa(BondPorts.SaPlayClip) && BondPorts.IsSa(BondPorts.SaSetSpeed), "sa range");
            T.Check(!BondPorts.IsSa(BondPorts.GiSetGain) && !BondPorts.IsSa(BondPorts.KernelSetParam), "sa boundaries");
            T.Check(BondPorts.IsKernel(BondPorts.KernelSetParam) && BondPorts.IsKernel(BondPorts.KernelTrigger), "kernel range");
            T.Check(!BondPorts.IsKernel(BondPorts.SaSetSpeed) && !BondPorts.IsKernel(BondPorts.WireControl), "kernel boundaries");

            var noop = new NoHostOpHandler();
            BondOp dummy = default;
            noop.Handle(ref dummy, 0);

            T.Equal(BondWire.HeaderBytes + 3 * sizeof(BondOp), BondWire.ByteSize(3), "wire packet byte size");

            const int N = 2;
            byte* pkt = stackalloc byte[BondWire.HeaderBytes + N * sizeof(BondOp)];
            *(uint*)(pkt + 0) = BondWire.Magic;
            *(uint*)(pkt + 4) = 42u;
            *(int*)(pkt + 8) = N;
            *(uint*)(pkt + 12) = BondWire.Version;
            *(ulong*)(pkt + 16) = 0x1122334455667788UL;
            *(ulong*)(pkt + 24) = 0x8877665544332211UL;

            BondOp* srcOps = (BondOp*)(pkt + BondWire.HeaderBytes);
            srcOps[0] = new BondOp { Kind = OpKind.GrantOpen, Frame = 42u, Issuer = 7, Seq = 1, Target = 19, Verb = 3, Amount = 100, OwnerArmGrant = 763, TriggerSlot = 17 };
            srcOps[1] = new BondOp { Kind = OpKind.Send, Frame = 42u, Issuer = 7, Seq = 2, Target = 20, Verb = 4, Amount = -50 };

            BondOp* outOps = stackalloc BondOp[4];
            Span<byte> pktSpan = new Span<byte>(pkt, BondWire.ByteSize(N));
            Span<BondOp> outSpan = new Span<BondOp>(outOps, 4);

            uint rf;
            ulong rp, rs;
            int rc;
            T.Check(BondWire.ReadFrame(pktSpan, out rf, out rp, out rs, outSpan, out rc), "valid packet parses");
            T.Equal(42u, rf, "wire frame");
            T.Check(rp == 0x1122334455667788UL && rs == 0x8877665544332211UL, "wire hashes");
            T.Equal(N, rc, "wire opCount");
            T.Check(outOps[0].Target == 19 && outOps[0].Amount == 100 && outOps[1].Target == 20 && outOps[1].Amount == -50, "wire ops exact");

            T.Equal(763u, outOps[0].OwnerArmGrant, "wire owner");
            T.Equal(17u, outOps[0].TriggerSlot, "wire trigger slot");

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
                T.Check(BondWire.ReadFrame(pktSpan, out rf, out rp, out rs, outSpan, out rc), "warm wire parse");
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            T.Equal(0, alloc, "wire read allocates nothing");

            T.Check(!BondWire.ReadFrame(pktSpan.Slice(0, BondWire.HeaderBytes - 1), out rf, out rp, out rs, outSpan, out rc), "short header rejected");
            T.Check(!BondWire.ReadFrame(pktSpan.Slice(0, BondWire.ByteSize(N) - 1), out rf, out rp, out rs, outSpan, out rc), "short body rejected");
            T.Check(!BondWire.ReadFrame(pktSpan, out rf, out rp, out rs, outSpan.Slice(0, 1), out rc), "small out buffer rejected");

            *(uint*)(pkt + 0) = 0xDEADBEEFu;
            T.Check(!BondWire.ReadFrame(pktSpan, out rf, out rp, out rs, outSpan, out rc), "bad magic rejected");
            *(uint*)(pkt + 0) = BondWire.Magic;
            *(uint*)(pkt + 12) = 0;
            outOps[0].Target = 41;
            T.Equal(BondWireReadResult.UnsupportedVersion, BondWire.DecodeFrame(pktSpan, out rf, out rp, out rs, outSpan, out rc), "unversioned packet rejected");
            T.Equal(0, rc, "old packet leaves count zero");
            T.Equal(41u, outOps[0].Target, "old packet leaves destination untouched");
            *(uint*)(pkt + 12) = BondWire.Version + 1;
            T.Equal(BondWireReadResult.UnsupportedVersion, BondWire.DecodeFrame(pktSpan, out rf, out rp, out rs, outSpan, out rc), "future version rejected");
            *(uint*)(pkt + 12) = BondWire.Version;
            *(int*)(pkt + 8) = -1;
            T.Check(!BondWire.ReadFrame(pktSpan, out rf, out rp, out rs, outSpan, out rc), "negative opCount rejected");

            const int MaxRows = 64;
            var storage = new byte[BondWire.ByteSize(MaxRows) + 3];
            var decodedRows = new BondOp[MaxRows];
            var sentinelRows = new BondOp[MaxRows];
            Array.Fill(sentinelRows, new BondOp { Frame = 17, Seq = 23, Target = 31, Amount = -9, OwnerArmGrant = 41 });
            var sentinelBytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(sentinelRows.AsSpan());
            foreach (int offset in new[] { 0, 1, 2, 3 })
            foreach (uint expectedFrame in new[] { 0u, 1u, 42u, uint.MaxValue })
            foreach (int rows in new[] { 0, 1, 2, 4, 8, 16, 32, MaxRows })
            {
                Span<byte> framePacket = storage.AsSpan(offset, BondWire.ByteSize(rows));
                framePacket.Clear();
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(framePacket, BondWire.Magic);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(framePacket.Slice(4), expectedFrame);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(framePacket.Slice(8), rows);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(framePacket.Slice(12), BondWire.Version);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(framePacket.Slice(16), 17);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(framePacket.Slice(24), 23);
                for (int row = 0; row < rows; row++)
                {
                    var wanted = new BondOp { Frame = expectedFrame, Seq = (uint)row, Issuer = 1,
                        Kind = OpKind.Send, Target = (uint)(100 + row), Amount = row + 1, Mask = BondIds.NoMask };
                    System.Runtime.InteropServices.MemoryMarshal.Write(framePacket.Slice(BondWire.HeaderBytes + row * sizeof(BondOp)), in wanted);
                }

                sentinelRows.AsSpan().CopyTo(decodedRows);
                var result = BondWire.DecodeFrame(framePacket, out rf, out rp, out rs, decodedRows, out rc);
                var decodedBytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(decodedRows.AsSpan());
                int bodyBytes = rows * sizeof(BondOp);
                T.Check(result == BondWireReadResult.Ok && rf == expectedFrame && rp == 17 && rs == 23 && rc == rows
                    && decodedBytes.Slice(0, bodyBytes).SequenceEqual(framePacket.Slice(BondWire.HeaderBytes))
                    && decodedBytes.Slice(bodyBytes).SequenceEqual(sentinelBytes.Slice(bodyBytes)),
                    "matching frame packet, offset " + offset + ", frame " + expectedFrame + ", rows " + rows);

                sentinelRows.AsSpan().CopyTo(decodedRows);
                result = BondWire.DecodeFrame(framePacket.Slice(0, framePacket.Length - 1), out rf, out rp, out rs, decodedRows, out rc);
                T.Check(result == BondWireReadResult.InvalidPacket && rf == 0 && rp == 0 && rs == 0 && rc == 0
                    && decodedBytes.SequenceEqual(sentinelBytes), "truncated frame leaves no output, rows " + rows);
                if (rows != 0)
                {
                    result = BondWire.DecodeFrame(framePacket, out rf, out rp, out rs, decodedRows.AsSpan(0, rows - 1), out rc);
                    T.Check(result == BondWireReadResult.InvalidPacket && rf == 0 && rp == 0 && rs == 0 && rc == 0
                        && decodedBytes.SequenceEqual(sentinelBytes), "short destination leaves no output, rows " + rows);

                    for (int mismatch = -1; mismatch < rows; mismatch++)
                    {
                        int at = mismatch < 0 ? 4 : BondWire.HeaderBytes + mismatch * sizeof(BondOp);
                        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(framePacket.Slice(at), expectedFrame ^ 0x80000000u);
                        sentinelRows.AsSpan().CopyTo(decodedRows);
                        result = BondWire.DecodeFrame(framePacket, out rf, out rp, out rs, decodedRows, out rc);
                        T.Check(result == BondWireReadResult.InvalidPacket && rf == 0 && rp == 0 && rs == 0 && rc == 0
                            && decodedBytes.SequenceEqual(sentinelBytes),
                            "mismatching frame packet leaves no output, offset " + offset + ", frame " + expectedFrame + ", rows " + rows + ", row " + mismatch);
                        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(framePacket.Slice(at), expectedFrame);
                    }
                }

                sentinelRows.AsSpan().CopyTo(decodedRows);
                T.Check(BondWire.ReadFrame(framePacket, out rf, out rp, out rs, decodedRows, out rc)
                    && rf == expectedFrame && rp == 17 && rs == 23 && rc == rows
                    && decodedBytes.Slice(0, bodyBytes).SequenceEqual(framePacket.Slice(BondWire.HeaderBytes))
                    && decodedBytes.Slice(bodyBytes).SequenceEqual(sentinelBytes.Slice(bodyBytes)),
                    "unchanged frame packet reads again, rows " + rows);
            }
        }

        public static void ChunkMask_words_and_foreach_differential()
        {
            T.Begin("chunkmask tail and scalar differential");
            int[] wordCounts = { 0, 1, 3, 4, 7, 8, 9, 15, 16, 17, 65 };
            ulong* a = stackalloc ulong[65];
            ulong* b = stackalloc ulong[65];
            ulong* dst = stackalloc ulong[65];
            ulong* refMask = stackalloc ulong[65];
            uint* visited = stackalloc uint[65 * 64];

            uint rng = 0x9E3779B9u;
            for (int wi = 0; wi < wordCounts.Length; wi++)
            {
                int w = wordCounts[wi];
                ChunkMask.Clear(a, w);
                ChunkMask.Fill(b, w);
                for (int i = 0; i < w; i++)
                {
                    T.Check(a[i] == 0UL && b[i] == ulong.MaxValue, "Fill 0/all");
                    rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                    ulong lo = rng;
                    rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                    ulong hi = rng;
                    a[i] = (i & 3) == 0 ? ulong.MaxValue : ((hi << 32) | lo);
                    rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                    lo = rng;
                    rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                    hi = rng;
                    b[i] = (i & 3) == 1 ? 0UL : ((hi << 32) | lo);
                }

                ChunkMask.And(dst, a, b, w);
                long expectedCount = 0;
                bool expectedAny = false;
                for (int i = 0; i < w; i++)
                {
                    refMask[i] = a[i] & b[i];
                    T.Check(dst[i] == refMask[i], "And word match");
                    ulong x = refMask[i];
                    while (x != 0) { expectedCount++; x &= x - 1; }
                    if (refMask[i] != 0) expectedAny = true;
                }
                T.Equal(expectedCount, ChunkMask.Count(dst, w), "Count differential");
                T.Check(ChunkMask.Any(dst, w) == expectedAny, "Any differential");

                SlotRecorder rec = default;
                rec.Out = visited;
                rec.Max = 65 * 64;
                long got = ChunkMask.ForEach(dst, w, ref rec);
                T.Equal(expectedCount, got, "ForEach count matches");
                T.Equal(expectedCount, (long)rec.Count, "ForEach visitor count matches");

                int idx = 0;
                for (uint s = 0; s < (uint)(w * 64); s++)
                {
                    bool set = ((refMask[s >> 6] >> (int)(s & 63)) & 1UL) != 0;
                    if (set)
                    {
                        T.Equal(s, visited[idx], "ForEach slot order");
                        idx++;
                    }
                }

                ChunkMask.Or(dst, a, b, w);
                for (int i = 0; i < w; i++) T.Check(dst[i] == (a[i] | b[i]), "Or word match");

                ChunkMask.AndNot(dst, a, b, w);
                for (int i = 0; i < w; i++) T.Check(dst[i] == (a[i] & ~b[i]), "AndNot word match");
            }
        }
    }
}
