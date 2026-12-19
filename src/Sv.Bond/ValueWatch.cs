using System;
using System.Collections.Generic;
using Bond;

namespace Sv.Bond
{
    /// <summary>
    /// Raises <see cref="EdgeKind.ValueDrop"/> and <see cref="EdgeKind.ValueRise"/> edges ("WHEN value Health drops")
    /// for the sv lanes an armed reactor listens to. Each watched lane keeps the value of every live unit at the end of
    /// the last observed frame; a frame's edges are the units whose value went down or up in that frame.
    /// It keeps no history: after a rewind it reads the restored sv world again, which holds exactly the values the
    /// straight run had at that frame, so a replay raises the same edges. A lane nobody listens to is forgotten, and a
    /// lane someone starts to listen to is read once without edges, so arming a rule never fires it on old changes.
    /// </summary>
    public sealed class ValueWatch
    {
        public const int Lanes = Reactors.DirectEdgeIds;

        readonly bool[] seeded = new bool[Lanes];
        readonly int[][] last = new int[Lanes][];
        readonly ulong[][] live = new ulong[Lanes][];

        public int Watched { get; private set; }
        public long EdgesRaised { get; private set; }

        static bool AnyListener(Reactors reactors)
        {
            const int kinds = (1 << (int)EdgeKind.ValueDrop) | (1 << (int)EdgeKind.ValueRise);
            return reactors.IsCreated && (reactors.KindMask & kinds) != 0;
        }

        public void Observe(Reactors reactors, World world, List<Edge> into)
        {
            if (!AnyListener(reactors))
            {
                if (Watched != 0) Forget();
                return;
            }
            int watched = 0;
            for (int lane = 0; lane < Lanes; lane++)
            {
                bool drop = reactors.Listens(EdgeKind.ValueDrop, (ushort)lane);
                bool rise = reactors.Listens(EdgeKind.ValueRise, (ushort)lane);
                if (!drop && !rise)
                {
                    seeded[lane] = false;
                    continue;
                }
                watched++;
                if (!seeded[lane])
                {
                    Seed(lane, world);
                    continue;
                }
                Compare(lane, world, drop, rise, into);
            }
            Watched = watched;
        }

        public void Reseed(Reactors reactors, World world)
        {
            Forget();
            if (!AnyListener(reactors)) return;
            int watched = 0;
            for (int lane = 0; lane < Lanes; lane++)
            {
                if (!reactors.Listens(EdgeKind.ValueDrop, (ushort)lane) && !reactors.Listens(EdgeKind.ValueRise, (ushort)lane)) continue;
                Seed(lane, world);
                watched++;
            }
            Watched = watched;
        }

        void Forget()
        {
            Array.Clear(seeded, 0, seeded.Length);
            Watched = 0;
        }

        void Fit(int lane, int chunks)
        {
            if (live[lane] == null || live[lane].Length < chunks)
            {
                int size = Math.Max(chunks, live[lane] == null ? 1 : live[lane].Length * 2);
                live[lane] = new ulong[size];
                last[lane] = new int[size * 64];
            }
        }

        void Seed(int lane, World world)
        {
            int chunks = world.ChunkCount;
            Fit(lane, chunks);
            ulong[] alive = live[lane];
            int[] values = last[lane];
            Array.Clear(alive, 0, alive.Length);
            for (int c = 0; c < chunks; c++)
            {
                ulong bits = world.LiveMask(c);
                alive[c] = bits;
                while (bits != 0)
                {
                    int slot = (c << 6) + Bits.Tzcnt(bits);
                    bits &= bits - 1;
                    values[slot] = world.Read(slot, lane);
                }
            }
            seeded[lane] = true;
        }

        void Compare(int lane, World world, bool drop, bool rise, List<Edge> into)
        {
            int chunks = world.ChunkCount;
            if (live[lane].Length < chunks)
            {
                ulong[] oldLive = live[lane];
                int[] oldLast = last[lane];
                Fit(lane, chunks);
                Array.Copy(oldLive, live[lane], oldLive.Length);
                Array.Copy(oldLast, last[lane], oldLast.Length);
            }
            ulong[] alive = live[lane];
            int[] values = last[lane];
            for (int c = 0; c < chunks; c++)
            {
                ulong now = world.LiveMask(c);
                ulong both = now & alive[c];
                ulong bits = now;
                while (bits != 0)
                {
                    int bit = Bits.Tzcnt(bits);
                    bits &= bits - 1;
                    int slot = (c << 6) + bit;
                    int value = world.Read(slot, lane);
                    if (((both >> bit) & 1UL) != 0)
                    {
                        int before = values[slot];
                        if (value < before && drop) { into.Add(new Edge(EdgeKind.ValueDrop, (ushort)lane, (uint)slot)); EdgesRaised++; }
                        else if (value > before && rise) { into.Add(new Edge(EdgeKind.ValueRise, (ushort)lane, (uint)slot)); EdgesRaised++; }
                    }
                    values[slot] = value;
                }
                alive[c] = now;
            }
        }
    }
}
