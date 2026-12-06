using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    public enum JournalAdd : byte
    {
        Ok = 0,
        OkLate = 1,     // stored, but for a frame that already ran: the host must rewind to it
        Duplicate = 2,  // this (issuer, seq) is already in that frame; nothing changed
        TooOld = 3,     // the frame left the window
        TooFar = 4,     // the frame is beyond the window
        Full = 5,       // no free nodes
        FrameFull = 6,  // the frame's budget is used up
        Invalid = 7,
    }

    /// <summary>
    /// The frame-indexed log of ops.
    ///
    /// Invariants
    ///   J1  Inside a frame, ops are kept in the order of their key (Issuer, Seq, Sub).
    ///       The order never depends on when or in what order the ops arrived.
    ///   J2  A command is stored whole or not at all (AddCommand is atomic).
    ///   J3  A command is stored at most once per frame (the same issuer and seq is a Duplicate).
    ///   J4  It keeps the frames [Base, Base + Window). Advance moves Base forward; nothing moves it back.
    ///   J5  No allocation after Create. Every loop is bounded by the window or by a frame's op count.
    ///
    /// Storage is a slab of nodes with a free list, and one sorted singly-linked list per frame.
    /// </summary>
    public readonly unsafe struct Journal
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Node
        {
            public BondOp Op;
            public int Next;
            public int Weight;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Bucket
        {
            public int Head, Tail, Ops;
            public long Weight;
        }

        struct Header
        {
            public Node* Nodes;
            public Bucket* Buckets;
            public int Capacity, Window, Mask, FreeHead, Used, KeepBack, MaxWeight;
            public uint Base, Current;
        }

        readonly Header* h;

        Journal(Header* header) { h = header; }

        /// <param name="ops">node capacity</param>
        /// <param name="window">frames kept; a power of two</param>
        /// <param name="keepBack">frames behind Current that stay (the rewind distance)</param>
        /// <param name="maxWeightPerFrame">budget per frame; an op weighs 1 unless the caller says otherwise</param>
        public static Journal Create(int ops, int window, int keepBack, int maxWeightPerFrame)
        {
            ValidateConfig(ops, window, keepBack, maxWeightPerFrame);
            Header* p = (Header*)Mem.Alloc(sizeof(Header));
            var journal = new Journal(p);
            try
            {
                p->Capacity = ops;
                p->Window = window;
                p->Mask = window - 1;
                p->KeepBack = keepBack;
                p->MaxWeight = maxWeightPerFrame;
                p->Nodes = (Node*)Mem.Alloc((long)ops * sizeof(Node));
                p->Buckets = (Bucket*)Mem.Alloc((long)window * sizeof(Bucket));
                for (int i = 0; i < ops; i++) p->Nodes[i].Next = i + 1 < ops ? i + 1 : -1;
                p->FreeHead = 0;
                for (int i = 0; i < window; i++) { p->Buckets[i].Head = -1; p->Buckets[i].Tail = -1; }
                return journal;
            }
            catch
            {
                journal.Dispose();
                throw;
            }
        }

        internal static void ValidateConfig(int ops, int window, int keepBack, int maxWeightPerFrame)
        {
            if (ops < 1) throw new ArgumentOutOfRangeException(nameof(ops));
            if (!Bits.IsPow2(window)) throw new ArgumentException("window must be a power of two", nameof(window));
            if (keepBack < 0 || keepBack >= window) throw new ArgumentOutOfRangeException(nameof(keepBack));
            if (maxWeightPerFrame < 1) throw new ArgumentOutOfRangeException(nameof(maxWeightPerFrame));
        }

        public void Dispose()
        {
            if (h == null) return;
            Mem.Free(h->Nodes);
            Mem.Free(h->Buckets);
            Mem.Free(h);
        }

        public bool IsCreated { get { return h != null; } }
        public int Capacity { get { return h->Capacity; } }
        public int Used { get { return h->Used; } }
        public int Window { get { return h->Window; } }
        public uint BaseFrame { get { return h->Base; } }
        public uint Current { get { return h->Current; } }

        public bool InWindow(uint frame) { return frame >= h->Base && frame - h->Base < (uint)h->Window; }

        // ---------------------------------------------------------------------------------
        //  Writing
        // ---------------------------------------------------------------------------------

        /// <summary>
        /// Stores one command. All ops must share Frame, Issuer and Seq; Sub is assigned here.
        /// weights may be null (every op weighs 1). All or nothing.
        /// </summary>
        public JournalAdd AddCommand(BondOp* ops, int count, int* weights) { return AddCommand(ops, count, weights, true); }

        /// <summary>
        /// The same, with a choice about the frame budget. A machine that only replays what another machine
        /// already accepted passes enforceBudget = false: the weight is still counted, but never refused.
        /// </summary>
        public JournalAdd AddCommand(BondOp* ops, int count, int* weights, bool enforceBudget)
        {
            if (count < 1 || count > 256) return JournalAdd.Invalid;
            uint frame = ops[0].Frame;
            ushort issuer = ops[0].Issuer;
            uint seq = ops[0].Seq;
            long weight = 0;
            for (int i = 0; i < count; i++)
            {
                if (ops[i].Frame != frame || ops[i].Issuer != issuer || ops[i].Seq != seq) return JournalAdd.Invalid;
                int w = weights != null ? weights[i] : 1;
                if (w < 0) return JournalAdd.Invalid;
                weight += w;
            }
            if (frame < h->Base) return JournalAdd.TooOld;
            if (frame - h->Base >= (uint)h->Window) return JournalAdd.TooFar;

            Bucket* b = h->Buckets + (frame & (uint)h->Mask);

            // Find the place. Commands mostly arrive in key order, so try the tail first.
            ulong key0 = BondOp.MakeKey(issuer, seq, 0);
            int prev = -1, cur = b->Head;
            if (b->Tail >= 0 && h->Nodes[b->Tail].Op.Key < key0)
            {
                prev = b->Tail;
                cur = -1;
            }
            else
            {
                while (cur >= 0 && h->Nodes[cur].Op.Key < key0) { prev = cur; cur = h->Nodes[cur].Next; }
                if (cur >= 0 && h->Nodes[cur].Op.Issuer == issuer && h->Nodes[cur].Op.Seq == seq) return JournalAdd.Duplicate;
            }
            if (h->Capacity - h->Used < count) return JournalAdd.Full;
            if (enforceBudget && b->Weight + weight > h->MaxWeight) return JournalAdd.FrameFull;

            // Nothing can fail from here on.
            int first = -1, last = -1;
            for (int i = 0; i < count; i++)
            {
                int n = h->FreeHead;
                Node* node = h->Nodes + n;
                h->FreeHead = node->Next;
                node->Op = ops[i];
                node->Op.Sub = (byte)i;
                node->Weight = weights != null ? weights[i] : 1;
                node->Next = -1;
                if (first < 0) first = n; else h->Nodes[last].Next = n;
                last = n;
            }
            h->Nodes[last].Next = cur;
            if (prev < 0) b->Head = first; else h->Nodes[prev].Next = first;
            if (cur < 0) b->Tail = last;
            b->Ops += count;
            b->Weight += weight;
            h->Used += count;
            return frame < h->Current ? JournalAdd.OkLate : JournalAdd.Ok;
        }

        /// <summary>Removes one command from a frame. The visitor sees each op as it leaves.</summary>
        public bool RemoveCommand<TVisitor>(uint frame, ushort issuer, uint seq, ref TVisitor removed)
            where TVisitor : struct, IOpVisitor
        {
            if (!InWindow(frame)) return false;
            Bucket* b = h->Buckets + (frame & (uint)h->Mask);
            int prev = -1, cur = b->Head;
            while (cur >= 0 && !(h->Nodes[cur].Op.Issuer == issuer && h->Nodes[cur].Op.Seq == seq))
            {
                prev = cur;
                cur = h->Nodes[cur].Next;
            }
            if (cur < 0) return false;
            while (cur >= 0 && h->Nodes[cur].Op.Issuer == issuer && h->Nodes[cur].Op.Seq == seq)
            {
                Node* node = h->Nodes + cur;
                int next = node->Next;
                removed.Visit(ref node->Op);
                b->Ops--;
                b->Weight -= node->Weight;
                node->Next = h->FreeHead;
                h->FreeHead = cur;
                h->Used--;
                cur = next;
            }
            if (prev < 0) b->Head = cur; else h->Nodes[prev].Next = cur;
            if (cur < 0) b->Tail = prev;
            return true;
        }

        void FreeFrame<TVisitor>(uint frame, ref TVisitor removed) where TVisitor : struct, IOpVisitor
        {
            Bucket* b = h->Buckets + (frame & (uint)h->Mask);
            if (b->Ops == 0) return;
            int cur = b->Head;
            while (cur >= 0)
            {
                Node* node = h->Nodes + cur;
                int next = node->Next;
                removed.Visit(ref node->Op);
                node->Next = h->FreeHead;
                h->FreeHead = cur;
                h->Used--;
                cur = next;
            }
            b->Head = -1; b->Tail = -1; b->Ops = 0; b->Weight = 0;
        }

        /// <summary>
        /// Tells the journal which frame the simulation is about to run, and lets frames older than
        /// current - keepBack go. The visitor sees every op that leaves, oldest frame first, in canonical
        /// order: that is the place to write a replay file.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Advance<TVisitor>(uint current, ref TVisitor evicted) where TVisitor : struct, IOpVisitor
        {
            h->Current = current;
            uint newBase = current > (uint)h->KeepBack ? current - (uint)h->KeepBack : 0;
            if (newBase <= h->Base) return;
            if (newBase - h->Base == 1 && h->Buckets[h->Base & (uint)h->Mask].Ops == 0)
            {
                h->Base = newBase;
                return;
            }
            AdvanceSlow(newBase, ref evicted);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void AdvanceSlow<TVisitor>(uint newBase, ref TVisitor evicted) where TVisitor : struct, IOpVisitor
        {
            uint span = newBase - h->Base;
            if (span > (uint)h->Window) span = (uint)h->Window;
            for (uint i = 0; i < span; i++) FreeFrame(h->Base + i, ref evicted);
            h->Base = newBase;
        }

        /// <summary>After a rewind: the frame the simulation will run next. Nothing is removed.</summary>
        public void SetCurrent(uint frame) { h->Current = frame; }

        /// <summary>Removes every op at or after fromFrame.</summary>
        public void Truncate<TVisitor>(uint fromFrame, ref TVisitor removed) where TVisitor : struct, IOpVisitor
        {
            if (h->Used == 0) return;
            uint start = fromFrame > h->Base ? fromFrame : h->Base;
            uint offset = start - h->Base;
            for (uint i = offset; i < (uint)h->Window; i++) FreeFrame(h->Base + i, ref removed);
        }

        // ---------------------------------------------------------------------------------
        //  Reading
        // ---------------------------------------------------------------------------------

        /// <summary>First node of a frame, or -1. Walk with Next. Order is canonical.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int First(uint frame) { return InWindow(frame) ? h->Buckets[frame & (uint)h->Mask].Head : -1; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Next(int node) { return h->Nodes[node].Next; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public BondOp* Op(int node) { return &h->Nodes[node].Op; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CountAt(uint frame) { return InWindow(frame) ? h->Buckets[frame & (uint)h->Mask].Ops : 0; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int WeightAt(uint frame)
        {
            if (!InWindow(frame)) return 0;
            long weight = h->Buckets[frame & (uint)h->Mask].Weight;
            return weight > int.MaxValue ? int.MaxValue : (int)weight;
        }

        /// <summary>Copies a frame's ops in canonical order (for the network or a file). Returns the count copied.</summary>
        public int CopyFrame(uint frame, BondOp* destination, int max)
        {
            int n = 0;
            for (int node = First(frame); node >= 0 && n < max; node = Next(node)) destination[n++] = h->Nodes[node].Op;
            return n;
        }

        /// <summary>A hash of a frame's ops in canonical order. Equal on every machine that holds the same ops.</summary>
        public ulong FrameHash(uint frame)
        {
            ulong hash = Hash64.Offset;
            for (int node = First(frame); node >= 0; node = Next(node))
                hash = Hash64.Bytes((byte*)&h->Nodes[node].Op, sizeof(BondOp), hash);
            return hash;
        }
    }
}
