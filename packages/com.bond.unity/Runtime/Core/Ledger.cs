using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bond
{
    /// <summary>One lasting effect. It remembers enough to undo itself.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Grant
    {
        public uint Id;
        public uint Born;
        public uint End;
        public uint Expire;
        public uint Seq;
        public uint Target;
        public uint Source;
        public int Amount;
        public ushort Issuer;
        public ushort Verb;
        public ushort Mask;
        public GrantKind Kind;
        public byte Depth;
        public uint OwnerArmGrant;
        public uint TriggerSlot;
        internal uint HeldOnceAt;
        internal int HashNext;
        internal int WheelPrev, WheelNext;

        public bool Live { get { return End == uint.MaxValue; } }
    }

    public interface IGrantVisitor { void Freed(ref Grant grant); }

    /// <summary>
    /// The registry of everything that can be taken back: stat grants, flags, host grants, armed reactors.
    /// The ledger is rewindable without a log. A closed grant is not deleted: it keeps the frame it closed
    /// (at a tombstone). Rewind(f) then is exact:
    ///   - born at or after f   -&gt; never existed at f     -&gt; delete
    ///   - closed at or after f -&gt; was still live at f     -&gt; live again
    /// Tombstones are queued in the order of End, so the suffix with Expire != 0 is the expiry wheel; nothing else is.
    /// No allocation after Create.
    /// </summary>
    public readonly unsafe struct Ledger
    {
        struct Header
        {
            public Grant* G;
            public int* HashHeads;
            public int* WheelHeads;
            public int* Tomb;
            public ulong* LiveBits;
            public uint* BlockMaxBorn;
            public int Capacity, FreeHead, Used, LiveCount, LiveReactors, BlockCount;
            public int HashMask, WheelMask, TombHead, TombMask, TombCount;
        }

        readonly Header* h;
        Ledger(Header* header) { h = header; }

        public static Ledger Create(int capacity, int wheelSlots)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            Header* p = (Header*)Mem.Alloc(sizeof(Header));
            p->Capacity = capacity;
            p->G = (Grant*)Mem.Alloc((long)capacity * sizeof(Grant));
            int hash = Bits.CeilPow2(capacity * 2);
            p->HashMask = hash - 1;
            p->HashHeads = (int*)Mem.Alloc((long)hash * 4);
            Mem.Fill(p->HashHeads, hash, -1);
            int wheel = Bits.CeilPow2(wheelSlots < 16 ? 16 : wheelSlots);
            p->WheelMask = wheel - 1;
            p->WheelHeads = (int*)Mem.Alloc((long)wheel * 4);
            Mem.Fill(p->WheelHeads, wheel, -1);
            int tomb = Bits.CeilPow2(capacity);
            p->TombMask = tomb - 1;
            p->Tomb = (int*)Mem.Alloc((long)tomb * 4);
            int blocks = (capacity + 63) >> 6;
            p->BlockCount = blocks;
            p->LiveBits = (ulong*)Mem.Alloc((long)blocks * 8);
            p->BlockMaxBorn = (uint*)Mem.Alloc((long)blocks * 4);
            for (int i = 0; i < capacity; i++) p->G[i].HashNext = i + 1 < capacity ? i + 1 : -1;
            p->FreeHead = 0;
            return new Ledger(p);
        }

        public void Dispose()
        {
            if (h == null) return;
            Mem.Free(h->G);
            Mem.Free(h->HashHeads);
            Mem.Free(h->WheelHeads);
            Mem.Free(h->Tomb);
            Mem.Free(h->LiveBits);
            Mem.Free(h->BlockMaxBorn);
            Mem.Free(h);
        }

        public bool IsCreated { get { return h != null; } }
        public int Capacity { get { return h->Capacity; } }
        public int LiveCount { get { return h->LiveCount; } }
        public int LiveReactors { get { return h->LiveReactors; } }
        public int UsedCount { get { return h->Used; } }
        public int FreeCount { get { return h->Capacity - h->Used; } }
        public int TombCount { get { return h->TombCount; } }
        public Grant* At(int entry) { return h->G + entry; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int HashOf(uint id) { return (int)(Hash64.Mix(id) & (ulong)h->HashMask); }

        /// <summary>The entry of an id (live or tombstone), or -1.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Find(uint id)
        {
            if (id == 0) return -1;
            for (int e = h->HashHeads[HashOf(id)]; e >= 0; e = h->G[e].HashNext)
                if (h->G[e].Id == id) return e;
            return -1;
        }

        public bool IsLive(uint id) { int e = Find(id); return e >= 0 && h->G[e].Live; }

        /// <summary>The next live entry at or after from, or -1. Uses the 64-bit LiveBits bitmap.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextLive(int from)
        {
            if ((uint)from >= (uint)h->Capacity) return -1;
            int b = from >> 6;
            ulong w = h->LiveBits[b] & (~0UL << (from & 63));
            if (w != 0) return (b << 6) + Bits.Tzcnt(w);
            for (b++; b < h->BlockCount; b++)
            {
                w = h->LiveBits[b];
                if (w != 0) return (b << 6) + Bits.Tzcnt(w);
            }
            return -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void MarkLive(int e, uint born)
        {
            int b = e >> 6;
            h->LiveBits[b] |= 1UL << (e & 63);
            if (born > h->BlockMaxBorn[b]) h->BlockMaxBorn[b] = born;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void ClearLive(int e)
        {
            h->LiveBits[e >> 6] &= ~(1UL << (e & 63));
        }

        /// <summary>Adds a live grant. False when the id is 0, already present, or the ledger is full.</summary>
        public bool Open(ref Grant proto, out int entry)
        {
            entry = -1;
            if (proto.Id == 0 || h->FreeHead < 0 || Find(proto.Id) >= 0) return false;
            int e = h->FreeHead;
            Grant* g = h->G + e;
            h->FreeHead = g->HashNext;
            *g = proto;
            g->End = uint.MaxValue;
            int bucket = HashOf(g->Id);
            g->HashNext = h->HashHeads[bucket];
            h->HashHeads[bucket] = e;
            g->WheelPrev = -1;
            g->WheelNext = -1;
            if (g->Expire != 0) WheelLink(e);
            MarkLive(e, g->Born);
            h->Used++;
            h->LiveCount++;
            if (g->Kind == GrantKind.Reactor) h->LiveReactors++;
            entry = e;
            return true;
        }

        /// <summary>Closes a live grant at a frame. It stays as a tombstone until Purge.</summary>
        public bool Close(int entry, uint frame)
        {
            Grant* g = h->G + entry;
            if (g->Id == 0 || !g->Live) return false;
            if (g->Expire != 0) WheelUnlink(entry);
            g->End = frame;
            ClearLive(entry);
            h->Tomb[(h->TombHead + h->TombCount) & h->TombMask] = entry;
            h->TombCount++;
            h->LiveCount--;
            if (g->Kind == GrantKind.Reactor) h->LiveReactors--;
            return true;
        }

        /// <summary>Removes a live grant as if it was never opened (used to roll back a failed open).</summary>
        public void Drop<TVisitor>(int entry, ref TVisitor visitor) where TVisitor : struct, IGrantVisitor
        {
            Grant* g = h->G + entry;
            if (g->Id == 0 || !g->Live) return;
            if (g->Expire != 0) WheelUnlink(entry);
            ClearLive(entry);
            h->LiveCount--;
            if (g->Kind == GrantKind.Reactor) h->LiveReactors--;
            FreeEntry(entry, ref visitor);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool HasDueAt(uint frame) { return h->WheelHeads[frame & (uint)h->WheelMask] >= 0; }

        /// <summary>
        /// The live grants that expire at this frame, sorted by id. Returns how many were written.
        /// The order is by id, so it does not depend on the order grants were linked in.
        /// </summary>
        public int Due(uint frame, int* entries, int max)
        {
            int head = h->WheelHeads[frame & (uint)h->WheelMask];
            if (head < 0) return 0;
            int n = 0;
            bool ascending = true, descending = true;
            uint last = 0;
            for (int e = head; e >= 0 && n < max; e = h->G[e].WheelNext)
            {
                if (h->G[e].Expire != frame) continue;
                uint id = h->G[e].Id;
                if (n != 0)
                {
                    ascending &= last < id;
                    descending &= last > id;
                }
                entries[n++] = e;
                last = id;
            }
            if (ascending) return n;
            if (descending)
            {
                for (int i = 0, j = n - 1; i < j; i++, j--)
                {
                    int tmp = entries[i]; entries[i] = entries[j]; entries[j] = tmp;
                }
            }
            else if (n <= 16)
            {
                for (int i = 1; i < n; i++)
                {
                    int e = entries[i], j = i;
                    while (j > 0 && h->G[entries[j - 1]].Id > h->G[e].Id)
                    {
                        entries[j] = entries[j - 1];
                        j--;
                    }
                    entries[j] = e;
                }
            }
            else
            {
                for (int i = n / 2 - 1; i >= 0; i--) SiftDown(entries, i, n);
                for (int end = n - 1; end > 0; end--)
                {
                    int maxEntry = entries[0]; entries[0] = entries[end]; entries[end] = maxEntry;
                    SiftDown(entries, 0, end);
                }
            }
            return n;
        }

        void SiftDown(int* entries, int i, int length)
        {
            int entry = entries[i];
            uint id = h->G[entry].Id;
            while (i < length / 2)
            {
                int child = i * 2 + 1;
                if (child + 1 < length && h->G[entries[child]].Id < h->G[entries[child + 1]].Id) child++;
                if (h->G[entries[child]].Id <= id) break;
                entries[i] = entries[child];
                i = child;
            }
            entries[i] = entry;
        }

        /// <summary>Puts the ledger back to the start of a frame. See the type comment for why this is exact.</summary>
        public void Rewind<TVisitor>(uint frame, ref TVisitor visitor) where TVisitor : struct, IGrantVisitor
        {
            // Tombstones are ordered by End, so the ones closed at or after `frame` are a suffix.
            while (h->TombCount > 0)
            {
                int e = h->Tomb[(h->TombHead + h->TombCount - 1) & h->TombMask];
                Grant* g = h->G + e;
                if (g->End < frame) break;
                h->TombCount--;
                if (g->Born >= frame)
                {
                    FreeEntry(e, ref visitor);
                }
                else
                {
                    g->End = uint.MaxValue;
                    h->LiveCount++;
                    if (g->Kind == GrantKind.Reactor) h->LiveReactors++;
                    if (g->Expire != 0) WheelLink(e);
                    MarkLive(e, g->Born);
                }
            }
            for (int b = 0; b < h->BlockCount; b++)
            {
                ulong w = h->LiveBits[b];
                if (w == 0) { h->BlockMaxBorn[b] = 0; continue; }
                if (h->BlockMaxBorn[b] < frame) continue;
                uint maxRemain = 0;
                int baseIdx = b << 6;
                ulong cur = w;
                while (cur != 0)
                {
                    int bit = Bits.Tzcnt(cur);
                    cur &= cur - 1;
                    int e = baseIdx + bit;
                    Grant* g = h->G + e;
                    if (g->Born >= frame)
                    {
                        if (g->Expire != 0) WheelUnlink(e);
                        ClearLive(e);
                        h->LiveCount--;
                        if (g->Kind == GrantKind.Reactor) h->LiveReactors--;
                        FreeEntry(e, ref visitor);
                    }
                    else if (g->Born > maxRemain)
                    {
                        maxRemain = g->Born;
                    }
                }
                h->BlockMaxBorn[b] = maxRemain;
            }
        }

        /// <summary>Frees tombstones that closed before a frame. They can no longer be rewound to.</summary>
        public void Purge<TVisitor>(uint beforeFrame, ref TVisitor visitor) where TVisitor : struct, IGrantVisitor
        {
            while (h->TombCount > 0)
            {
                int e = h->Tomb[h->TombHead & h->TombMask];
                if (h->G[e].End >= beforeFrame) break;
                h->TombHead = (h->TombHead + 1) & h->TombMask;
                h->TombCount--;
                FreeEntry(e, ref visitor);
            }
        }

        // ---------------------------------------------------------------------------------

        void FreeEntry<TVisitor>(int e, ref TVisitor visitor) where TVisitor : struct, IGrantVisitor
        {
            ClearLive(e);
            Grant* g = h->G + e;
            visitor.Freed(ref *g);
            int bucket = HashOf(g->Id);
            int prev = -1;
            for (int c = h->HashHeads[bucket]; c >= 0; prev = c, c = h->G[c].HashNext)
            {
                if (c != e) continue;
                if (prev < 0) h->HashHeads[bucket] = g->HashNext; else h->G[prev].HashNext = g->HashNext;
                break;
            }
            *g = default;
            g->HashNext = h->FreeHead;
            h->FreeHead = e;
            h->Used--;
        }

        void WheelLink(int e)
        {
            Grant* g = h->G + e;
            int bucket = (int)(g->Expire & (uint)h->WheelMask);
            int head = h->WheelHeads[bucket];
            g->WheelPrev = -1;
            g->WheelNext = head;
            if (head >= 0) h->G[head].WheelPrev = e;
            h->WheelHeads[bucket] = e;
        }

        void WheelUnlink(int e)
        {
            Grant* g = h->G + e;
            int prev = g->WheelPrev, next = g->WheelNext;
            if (prev < 0) h->WheelHeads[(int)(g->Expire & (uint)h->WheelMask)] = next;
            else h->G[prev].WheelNext = next;
            if (next >= 0) h->G[next].WheelPrev = prev;
            g->WheelPrev = -1;
            g->WheelNext = -1;
        }
    }
}
