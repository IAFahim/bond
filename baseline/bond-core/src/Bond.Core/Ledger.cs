using System;
using System.Runtime.InteropServices;

namespace Bond
{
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
        internal int HashNext;
        internal int WheelPrev, WheelNext;

        public bool Live { get { return End == uint.MaxValue; } }
    }

    public interface IGrantVisitor { void Freed(ref Grant grant); }

    public readonly unsafe struct Ledger
    {
        struct Header
        {
            public Grant* G;
            public int* HashHeads;
            public int* WheelHeads;
            public int* Tomb;
            public int Capacity, FreeHead, Used, LiveCount;
            public int HashMask, WheelMask, TombMask, TombHead, TombCount;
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
            Mem.Free(h);
        }

        public bool IsCreated { get { return h != null; } }
        public int Capacity { get { return h->Capacity; } }
        public int LiveCount { get { return h->LiveCount; } }
        public int UsedCount { get { return h->Used; } }
        public int FreeCount { get { return h->Capacity - h->Used; } }

        public Grant* At(int entry) { return h->G + entry; }

        int HashOf(uint id) { return (int)(Hash64.Mix(id) & (ulong)h->HashMask); }

        public int Find(uint id)
        {
            if (id == 0) return -1;
            for (int e = h->HashHeads[HashOf(id)]; e >= 0; e = h->G[e].HashNext)
                if (h->G[e].Id == id) return e;
            return -1;
        }

        public bool IsLive(uint id)
        {
            int e = Find(id);
            return e >= 0 && h->G[e].Live;
        }

        public int NextLive(int from)
        {
            for (int e = from < 0 ? 0 : from; e < h->Capacity; e++)
                if (h->G[e].Id != 0 && h->G[e].Live) return e;
            return -1;
        }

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
            h->Used++;
            h->LiveCount++;
            entry = e;
            return true;
        }

        public bool Close(int entry, uint frame)
        {
            Grant* g = h->G + entry;
            if (g->Id == 0 || !g->Live) return false;
            if (g->Expire != 0) WheelUnlink(entry);
            g->End = frame;
            h->Tomb[(h->TombHead + h->TombCount) & h->TombMask] = entry;
            h->TombCount++;
            h->LiveCount--;
            return true;
        }

        public void Drop<TVisitor>(int entry, ref TVisitor visitor) where TVisitor : struct, IGrantVisitor
        {
            Grant* g = h->G + entry;
            if (g->Id == 0 || !g->Live) return;
            if (g->Expire != 0) WheelUnlink(entry);
            h->LiveCount--;
            FreeEntry(entry, ref visitor);
        }

        public int Due(uint frame, int* entries, int max)
        {
            int n = 0;
            for (int e = h->WheelHeads[frame & (uint)h->WheelMask]; e >= 0 && n < max; e = h->G[e].WheelNext)
            {
                if (h->G[e].Expire != frame) continue;
                int i = n++;
                while (i > 0 && h->G[entries[i - 1]].Id > h->G[e].Id) { entries[i] = entries[i - 1]; i--; }
                entries[i] = e;
            }
            return n;
        }

        public void Rewind<TVisitor>(uint frame, ref TVisitor visitor) where TVisitor : struct, IGrantVisitor
        {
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
                    if (g->Expire != 0) WheelLink(e);
                }
            }
            for (int e = 0; e < h->Capacity; e++)
            {
                Grant* g = h->G + e;
                if (g->Id == 0 || !g->Live || g->Born < frame) continue;
                if (g->Expire != 0) WheelUnlink(e);
                h->LiveCount--;
                FreeEntry(e, ref visitor);
            }
        }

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

        void FreeEntry<TVisitor>(int e, ref TVisitor visitor) where TVisitor : struct, IGrantVisitor
        {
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
            int bucket = (int)(g->Expire & (uint)h->WheelMask);
            if (g->WheelPrev >= 0) h->G[g->WheelPrev].WheelNext = g->WheelNext; else h->WheelHeads[bucket] = g->WheelNext;
            if (g->WheelNext >= 0) h->G[g->WheelNext].WheelPrev = g->WheelPrev;
            g->WheelPrev = -1;
            g->WheelNext = -1;
        }
    }
}
