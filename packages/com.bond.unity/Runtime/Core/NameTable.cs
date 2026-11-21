using System;
using System.Runtime.InteropServices;

namespace Bond
{
    public enum NameHit : byte { Missing = 0, Found = 1, Ambiguous = 2 }

    /// <summary>
    /// Spoken names to slots. Keys are Hash64.Name values. Two units may share a name; then a lookup says
    /// Ambiguous and the Bond asks back instead of guessing. Open addressing with linear probing and
    /// backward-shift deletion, so there are no tombstones and no allocation after Create.
    /// </summary>
    public readonly unsafe struct NameTable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Entry
        {
            public ulong Hash;
            public uint Slot;
            public uint Used;
        }

        struct Header
        {
            public Entry* Entries;
            public int Capacity, Mask, Count, MaxCount;
        }

        readonly Header* h;

        NameTable(Header* header) { h = header; }

        /// <summary>Holds up to names entries. The table is kept at most half full.</summary>
        public static NameTable Create(int names)
        {
            if (names < 1) names = 1;
            Header* p = (Header*)Mem.Alloc(sizeof(Header));
            p->Capacity = Bits.CeilPow2(names * 2);
            p->Mask = p->Capacity - 1;
            p->MaxCount = names;
            p->Entries = (Entry*)Mem.Alloc((long)p->Capacity * sizeof(Entry));
            return new NameTable(p);
        }

        public void Dispose()
        {
            if (h == null) return;
            Mem.Free(h->Entries);
            Mem.Free(h);
        }

        public bool IsCreated { get { return h != null; } }
        public int Count { get { return h->Count; } }

        int Home(ulong hash) { return (int)(Hash64.Mix(hash) & (ulong)h->Mask); }

        /// <summary>False when the table is full or this exact (name, slot) pair is already there.</summary>
        public bool Add(ulong hash, uint slot)
        {
            if (h->Count >= h->MaxCount) return false;
            int i = Home(hash);
            while (h->Entries[i].Used != 0)
            {
                if (h->Entries[i].Hash == hash && h->Entries[i].Slot == slot) return false;
                i = (i + 1) & h->Mask;
            }
            h->Entries[i].Hash = hash;
            h->Entries[i].Slot = slot;
            h->Entries[i].Used = 1;
            h->Count++;
            return true;
        }

        public bool Remove(ulong hash, uint slot)
        {
            int i = Home(hash);
            while (h->Entries[i].Used != 0)
            {
                if (h->Entries[i].Hash == hash && h->Entries[i].Slot == slot)
                {
                    RemoveAt(i);
                    return true;
                }
                i = (i + 1) & h->Mask;
            }
            return false;
        }

        // Knuth 6.4, algorithm R: close the hole by moving later entries of the same run back.
        void RemoveAt(int hole)
        {
            int i = hole;
            int j = i;
            while (true)
            {
                j = (j + 1) & h->Mask;
                if (h->Entries[j].Used == 0) break;
                int k = Home(h->Entries[j].Hash);
                // Entry j may stay where it is when its home k lies cyclically in (i, j].
                bool stays = i <= j ? (i < k && k <= j) : (i < k || k <= j);
                if (stays) continue;
                h->Entries[i] = h->Entries[j];
                i = j;
            }
            h->Entries[i].Used = 0;
            h->Entries[i].Hash = 0;
            h->Entries[i].Slot = 0;
            h->Count--;
        }

        public NameHit Lookup(ulong hash, out uint slot)
        {
            slot = BondIds.NoSlot;
            int found = 0;
            int i = Home(hash);
            while (h->Entries[i].Used != 0)
            {
                if (h->Entries[i].Hash == hash)
                {
                    if (found == 0) slot = h->Entries[i].Slot;
                    found++;
                    if (found > 1) { slot = BondIds.NoSlot; return NameHit.Ambiguous; }
                }
                i = (i + 1) & h->Mask;
            }
            return found == 1 ? NameHit.Found : NameHit.Missing;
        }
    }
}
