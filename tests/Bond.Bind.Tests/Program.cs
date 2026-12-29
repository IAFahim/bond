using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Bond.Bind.Tests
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
    }

    struct Rng
    {
        ulong s;

        public Rng(ulong seed) { s = seed * 0x9E3779B97F4A7C15UL + 1; }

        public ulong Next()
        {
            s ^= s >> 12;
            s ^= s << 25;
            s ^= s >> 27;
            return s * 0x2545F4914F6CDD1DUL;
        }

        public int Range(int lo, int hi) { return lo + (int)(Next() % (ulong)(hi - lo)); }

        public float Float(float lo, float hi) { return lo + (float)((Next() >> 40) / (double)(1UL << 24)) * (hi - lo); }
    }

    static unsafe class Native
    {
        static readonly List<IntPtr> owned = new List<IntPtr>();

        public static T* New<T>(long count) where T : unmanaged
        {
            T* p = (T*)BindMemory.Alloc(count * sizeof(T));
            owned.Add((IntPtr)p);
            return p;
        }

        public static void FreeAll()
        {
            foreach (IntPtr p in owned) BindMemory.Free((void*)p);
            owned.Clear();
        }
    }

    static unsafe class Program
    {
        static int ran;

        static void Run(string name, Action test)
        {
            int before = T.Failures, checksBefore = T.Checks;
            T.Begin(name);
            Stopwatch watch = Stopwatch.StartNew();
            try { test(); }
            catch (Exception e) { T.Check(false, "threw " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace); }
            finally { Native.FreeAll(); }
            ran++;
            Console.WriteLine((T.Failures == before ? "  ok    " : "  FAIL  ") + name.PadRight(60) + (T.Checks - checksBefore).ToString("N0").PadLeft(12) + " checks " + watch.ElapsedMilliseconds.ToString().PadLeft(6) + " ms");
        }

        static int Main()
        {
            Console.WriteLine("Bond.Bind against its slow form" + (Vector() ? " (vector paths on)" : " (scalar paths only)"));
            Run("lane rows match the slow form in every layout", Tests.Lane_rows_match_the_slow_form_in_every_layout);
            Run("a gated lane row writes only what changed", Tests.A_gated_lane_row_writes_only_what_changed);
            Run("a new member is written once even if its value looks unchanged", Tests.A_new_member_is_written_once_even_if_its_value_looks_unchanged);
            Run("a returning member is republished only once", Tests.A_returning_member_is_republished_only_once);
            Run("mapped lane rows follow the map and skip unmapped bodies", Tests.Mapped_lane_rows_follow_the_map);
            Run("flag rows match the slow form for every source and target", Tests.Flag_rows_match_the_slow_form);
            Run("add rows match the slow form, dense, strided and mapped", Tests.Add_rows_match_the_slow_form);
            Run("rows run in table order: the later flag wins, adds sum in order", Tests.Rows_run_in_table_order);
            Run("an unused row touches nothing", Tests.An_unused_row_touches_nothing);
            Run("vector and scalar paths give the same bits", Tests.Vector_and_scalar_paths_give_the_same_bits);
            Run("warm runs allocate nothing", Tests.Warm_runs_allocate_nothing);
            Run("a rewind and replay lands on the same columns", Tests.A_rewind_and_replay_lands_on_the_same_columns);
            Run("bad rows are refused with a reason", Tests.Bad_rows_are_refused_with_a_reason);
            Run("the table reads back as text", Tests.The_table_reads_back_as_text);
            Run("rows write straight into an array of body structs", Tests.Rows_write_straight_into_an_array_of_body_structs);
            Console.WriteLine();
            Console.WriteLine(T.Failures == 0
                ? "Bond.Bind.Tests: all green (" + ran + " tests, " + T.Checks.ToString("N0") + " checks)"
                : "Bond.Bind.Tests: " + T.Failures + " FAILED of " + T.Checks.ToString("N0") + " checks");
            return T.Failures == 0 ? 0 : 1;
        }

        static bool Vector()
        {
#if NET7_0_OR_GREATER && !BOND_PORTABLE
            return System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated;
#else
            return false;
#endif
        }
    }

    static unsafe class Tests
    {
        const int Lanes = 3;
        const int LaneIndex = 1;

        sealed class LaneStore
        {
            public int Capacity, Chunks;
            public int* Data;
            public int** Table;

            public LaneStore(int capacity)
            {
                Capacity = capacity;
                Chunks = Bits.Words(capacity);
                Data = Native.New<int>((long)Chunks * Lanes * 64);
                Table = (int**)Native.New<IntPtr>(Chunks);
                for (int c = 0; c < Chunks; c++) Table[c] = Data + (long)c * Lanes * 64 + LaneIndex * 64;
            }

            public ref int At(int i) { return ref Data[(long)(i >> 6) * Lanes * 64 + LaneIndex * 64 + (i & 63)]; }

            public IntSource Source(int layout)
            {
                if (layout == 0) return IntSource.Strided(Data + LaneIndex * 64, Lanes * 64);
                return IntSource.ChunkTable(Table);
            }
        }

        static void FillMembers(ref Rng rng, ulong* words, int capacity)
        {
            int chunks = Bits.Words(capacity);
            for (int c = 0; c < chunks; c++)
            {
                int pick = rng.Range(0, 4);
                words[c] = pick == 0 ? 0UL : pick == 1 ? ulong.MaxValue : pick == 2 ? rng.Next() : 1UL << rng.Range(0, 64);
            }
            int tail = capacity & 63;
            if (tail != 0) words[chunks - 1] &= (1UL << tail) - 1;
        }

        static float SlowConvert(in LaneToFloatRow row, int v)
        {
            float x = (float)v * row.Scale;
            float f;
            if (row.Conversion == Conversion.Reciprocal) f = x > 0f ? 1f / x : 0f;
            else f = x + row.Offset;
            if (f < row.Min) f = row.Min;
            if (f > row.Max) f = row.Max;
            return f;
        }

        static bool SameBits(float a, float b) { return BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b); }

        static int Popcount(ulong* words, int chunks)
        {
            int n = 0;
            for (int c = 0; c < chunks; c++) n += Bits.Count(words[c]);
            return n;
        }

        static void LaneStory(ulong seed, int capacity, int layout, Conversion conversion, bool gated, bool scalar, bool mapped, int targetStride = 4)
        {
            var rng = new Rng(seed);
            var store = new LaneStore(capacity);
            int chunks = store.Chunks, padded = chunks * 64;
            byte* targetBytes = Native.New<byte>((long)padded * targetStride);
            ulong* members = Native.New<ulong>(chunks);
            ulong* dirty = Native.New<ulong>(chunks);
            int* map = mapped ? Native.New<int>(padded) : null;
            for (int i = 0; i < padded; i++) *(float*)(targetBytes + (long)i * targetStride) = 7.5f;
            float* target = (float*)targetBytes;
            for (int i = 0; i < capacity; i++) store.At(i) = rng.Range(-3, 40);
            if (mapped)
                for (int i = 0; i < padded; i++) map[i] = i < capacity && rng.Range(0, 5) != 0 ? rng.Range(0, capacity) : -1;
            FillMembers(ref rng, members, capacity);

            using var table = new BindTable(capacity);
            table.Scalar = scalar;
            LaneToFloatRow row = conversion == Conversion.Reciprocal
                ? LaneToFloatRow.Reciprocal(store.Source(layout), target, members, 0.25f)
                : LaneToFloatRow.Linear(store.Source(layout), target, members, 0.001f * rng.Range(1, 2000), 0.5f);
            if (conversion == Conversion.Linear) { row.Min = -0.01f; row.Max = 20f; }
            row.Gated = gated;
            row.Dirty = dirty;
            row.Map = map;
            row.TargetStride = targetStride == 4 ? 0 : targetStride;
            table.AddLane(row);

            float[] slow = new float[padded];
            int[] shadow = new int[padded];
            bool[] seen = new bool[padded];
            for (int i = 0; i < padded; i++) slow[i] = 7.5f;
            string tag = "seed " + seed + " cap " + capacity + " layout " + layout + " " + conversion + (gated ? " gated" : "") + (scalar ? " scalar" : "") + (mapped ? " mapped" : "") + " target stride " + targetStride;

            for (int frame = 0; frame < 24; frame++)
            {
                if (frame == 9) FillMembers(ref rng, members, capacity);
                int changes = frame % 4 == 3 ? 0 : rng.Range(0, capacity / 3 + 2);
                for (int k = 0; k < changes; k++) store.At(rng.Range(0, capacity)) = rng.Range(-3, 40);
                for (int c = 0; c < chunks; c++) dirty[c] = 0;

                table.Run();

                var slowDirty = new ulong[chunks];
                long expectTouched = 0;
                for (int i = 0; i < capacity; i++)
                {
                    if (!Bits.Get(members, i)) continue;
                    expectTouched++;
                    int s = mapped ? map[i] : i;
                    if (s < 0) continue;
                    int v = store.At(s);
                    bool skip = gated && seen[i] && shadow[i] == v;
                    if (gated) seen[i] = true;
                    if (skip) continue;
                    if (gated) shadow[i] = v;
                    slow[i] = SlowConvert(row, v);
                    slowDirty[i >> 6] |= 1UL << (i & 63);
                }
                bool same = true;
                for (int i = 0; i < padded && same; i++)
                {
                    float got = *(float*)(targetBytes + (long)i * targetStride);
                    if (!SameBits(slow[i], got)) { same = false; T.Check(false, tag + " frame " + frame + " body " + i + ": slow " + slow[i] + ", table " + got); }
                }
                if (same) T.Check(true, "");
                bool dirtySame = true;
                for (int c = 0; c < chunks; c++) dirtySame &= slowDirty[c] == dirty[c];
                T.Check(dirtySame, tag + " frame " + frame + ": dirty bits differ");
                T.Check(table.Touched == expectTouched, tag + " frame " + frame + ": touched " + table.Touched + ", expected " + expectTouched);
            }
        }

        public static void Lane_rows_match_the_slow_form_in_every_layout()
        {
            ulong seed = 1;
            foreach (int capacity in new[] { 1, 63, 64, 1000, 4096 })
                for (int layout = 0; layout < 2; layout++)
                    foreach (Conversion conversion in new[] { Conversion.Linear, Conversion.Reciprocal })
                        foreach (bool gated in new[] { true, false })
                            foreach (bool scalar in new[] { false, true })
                            {
                                LaneStory(seed++, capacity, layout, conversion, gated, scalar, false);
                                LaneStory(seed++, capacity, layout, conversion, gated, scalar, false, 20);
                            }
        }

        public static void Mapped_lane_rows_follow_the_map()
        {
            ulong seed = 500;
            foreach (int capacity in new[] { 64, 700, 2048 })
                foreach (bool gated in new[] { true, false })
                    foreach (bool scalar in new[] { false, true })
                    {
                        LaneStory(seed++, capacity, 0, Conversion.Linear, gated, scalar, true);
                        LaneStory(seed++, capacity, 0, Conversion.Linear, gated, scalar, true, 12);
                    }
        }

        public static void A_gated_lane_row_writes_only_what_changed()
        {
            foreach (bool scalar in new[] { false, true })
            {
                int capacity = 4096, chunks = 64;
                int* lane = Native.New<int>(capacity);
                float* target = Native.New<float>(capacity);
                ulong* members = Native.New<ulong>(chunks);
                ulong* dirty = Native.New<ulong>(chunks);
                Bits.SetRange(members, 0, capacity);
                for (int i = 0; i < capacity; i++) lane[i] = 70000;
                using var table = new BindTable(capacity);
                table.Scalar = scalar;
                var row = LaneToFloatRow.Reciprocal(IntSource.Dense(lane), target, members, 0.001f);
                row.Dirty = dirty;
                table.AddLane(row);
                table.Run();
                T.Check(Popcount(dirty, chunks) == capacity, "the first run writes every member");
                T.Check(SameBits(target[17], 1f / (70000f * 0.001f)), "mass 70 kg gives inverse mass 1/70");
                for (int c = 0; c < chunks; c++) dirty[c] = 0;
                table.Run();
                T.Check(Popcount(dirty, chunks) == 0, "nothing changed, nothing written");
                lane[5] = 0;
                lane[700] = 90000;
                lane[4095] = -5;
                table.Run();
                T.Check(Popcount(dirty, chunks) == 3, "three changes, three writes, got " + Popcount(dirty, chunks));
                T.Check(target[5] == 0f && target[4095] == 0f, "zero or negative mass is static: inverse mass 0");
                T.Check(SameBits(target[700], 1f / (90000f * 0.001f)), "mass 90 kg gives inverse mass 1/90");
            }
        }

        public static void A_new_member_is_written_once_even_if_its_value_looks_unchanged()
        {
            foreach (bool scalar in new[] { false, true })
            {
                int capacity = 128;
                int* lane = Native.New<int>(capacity);
                float* target = Native.New<float>(capacity);
                ulong* members = Native.New<ulong>(2);
                for (int i = 0; i < capacity; i++) target[i] = -1f;
                members[0] = ulong.MaxValue;
                using var table = new BindTable(capacity);
                table.Scalar = scalar;
                table.AddLane(LaneToFloatRow.Linear(IntSource.Dense(lane), target, members, 1f));
                table.Run();
                T.Check(target[64] == -1f, "a body outside the row is not written");
                members[1] = ulong.MaxValue;
                table.Run();
                T.Check(target[64] == 0f && target[127] == 0f, "a body that joins is written on its first run, though its lane holds the shadow's zero");
                target[3] = 9f;
                table.Reprime();
                table.Run();
                T.Check(target[3] == 0f, "Reprime writes every member again");
            }
        }

        public static void A_returning_member_is_republished_only_once()
        {
            foreach (bool scalar in new[] { false, true })
            foreach (int leave in new[] { 0, 1, 2 })
            {
                const int capacity = 128;
                int* lane = Native.New<int>(capacity);
                float* target = Native.New<float>(capacity);
                ulong* members = Native.New<ulong>(2);
                ulong* dirty = Native.New<ulong>(2);
                int* map = leave == 2 ? Native.New<int>(capacity) : null;
                for (int i = 0; i < capacity; i++)
                {
                    lane[i] = 17 + i;
                    target[i] = -1f;
                    if (map != null) map[i] = i;
                }
                members[0] = members[1] = ulong.MaxValue;
                using var table = new BindTable(capacity);
                table.Scalar = scalar;
                var row = LaneToFloatRow.Linear(IntSource.Dense(lane), target, members, 1f);
                row.Dirty = dirty;
                row.Map = map;
                table.AddLane(row);
                table.Run();
                string tag = "scalar " + scalar + " leave " + leave;
                T.Check(dirty[0] == ulong.MaxValue && dirty[1] == ulong.MaxValue, tag + ": initial writes");
                T.Check(target[17] == lane[17], tag + ": initial value");

                // Remove one member, a whole chunk, or the map's destination link.
                // Another system may now write the released target. Its same source
                // value must be published again on rejoining this row.
                ulong returning = leave == 1 ? ulong.MaxValue : 1UL << 17;
                if (map != null) map[17] = -1;
                else members[0] &= ~returning;
                for (int i = 0; i < 64; i++)
                    if ((returning & (1UL << i)) != 0) target[i] = -777f;
                lane[64] = 987;
                dirty[0] = dirty[1] = 0;
                table.Run();
                bool notWritten = true;
                for (int i = 0; i < 64; i++)
                    if ((returning & (1UL << i)) != 0) notWritten &= target[i] == -777f;
                T.Check(notWritten && dirty[0] == 0, tag + ": nonmembers stay untouched");
                T.Check(target[64] == 987f && dirty[1] == 1UL, tag + ": continuously bound changed lane still writes");

                if (map != null) map[17] = 17;
                else members[0] |= returning;
                dirty[0] = dirty[1] = 0;
                table.Run();
                bool restored = true;
                for (int i = 0; i < 64; i++)
                    if ((returning & (1UL << i)) != 0) restored &= target[i] == lane[i];
                T.Check(restored, tag + ": same-source returning members must be written");
                T.Check(dirty[0] == returning && dirty[1] == 0, tag + ": precisely returning members reported dirty");

                dirty[0] = dirty[1] = 0;
                table.Run();
                T.Check(dirty[0] == 0 && dirty[1] == 0, tag + ": unchanged continuing members stay clean");
            }
        }

        static bool SlowFlag(in FlagSelectRow row, int s, int* laneValues, byte* bytes, ulong* bits)
        {
            if (row.From == FlagFrom.IntLane) return laneValues[s] >= row.Threshold;
            if (row.From == FlagFrom.Bytes) return bytes[(long)s * row.ByteStride] != 0;
            return Bits.Get(bits, s);
        }

        public static void Flag_rows_match_the_slow_form()
        {
            ulong seed = 900;
            foreach (int capacity in new[] { 64, 1000, 4096 })
                foreach (FlagFrom from in new[] { FlagFrom.IntLane, FlagFrom.Bytes, FlagFrom.Bits })
                    foreach (FlagInto into in new[] { FlagInto.Words, FlagInto.Bits })
                        foreach (bool mapped in new[] { false, true })
                            foreach (bool scalar in new[] { false, true })
                                foreach (int stride in new[] { 1, 3 })
                                    FlagStory(seed++, capacity, from, into, mapped, scalar, stride, stride == 1 ? 4 : 8);
        }

        static void FlagStory(ulong seed, int capacity, FlagFrom from, FlagInto into, bool mapped, bool scalar, int stride, int wordStride)
        {
            var rng = new Rng(seed);
            int chunks = Bits.Words(capacity), padded = chunks * 64;
            int* lane = Native.New<int>(padded);
            byte* bytes = Native.New<byte>((long)padded * stride + 64);
            ulong* sourceBits = Native.New<ulong>(chunks);
            byte* wordBytes = Native.New<byte>((long)padded * wordStride);
            ulong* targetBits = Native.New<ulong>(chunks);
            ulong* members = Native.New<ulong>(chunks);
            ulong* changed = Native.New<ulong>(chunks);
            int* map = mapped ? Native.New<int>(padded) : null;
            for (int i = 0; i < padded; i++) *(uint*)(wordBytes + (long)i * wordStride) = (uint)rng.Next();
            for (int c = 0; c < chunks; c++) targetBits[c] = rng.Next();
            if (mapped)
                for (int i = 0; i < padded; i++) map[i] = rng.Range(0, 6) == 0 ? -1 : rng.Range(0, capacity);
            uint[] slowWords = new uint[padded];
            ulong[] slowBits = new ulong[chunks];
            for (int i = 0; i < padded; i++) slowWords[i] = *(uint*)(wordBytes + (long)i * wordStride);
            for (int c = 0; c < chunks; c++) slowBits[c] = targetBits[c];

            var row = new FlagSelectRow
            {
                From = from,
                Lane = IntSource.Dense(lane),
                Threshold = 3,
                Bytes = bytes + 1,
                ByteStride = stride,
                SourceBits = sourceBits,
                Into = into,
                Words = (uint*)wordBytes,
                WordStride = wordStride == 4 ? 0 : wordStride,
                Mask = (uint)rng.Next() | 1u,
                On = (uint)rng.Next(),
                Off = (uint)rng.Next(),
                TargetBits = targetBits,
                Members = members,
                Changed = changed,
                Map = map,
            };
            using var table = new BindTable(capacity);
            table.Scalar = scalar;
            table.AddFlag(row);
            string tag = "seed " + seed + " " + from + " into " + into + (mapped ? " mapped" : "") + (scalar ? " scalar" : "") + " stride " + stride + " word stride " + wordStride;

            for (int frame = 0; frame < 12; frame++)
            {
                FillMembers(ref rng, members, capacity);
                for (int i = 0; i < capacity; i++)
                {
                    lane[i] = rng.Range(-5, 10);
                    bytes[(long)i * stride + 1] = (byte)(rng.Range(0, 3) == 0 ? 0 : rng.Range(1, 255));
                }
                for (int c = 0; c < chunks; c++) { sourceBits[c] = rng.Next(); changed[c] = 0; }
                int tail = capacity & 63;
                if (tail != 0) sourceBits[chunks - 1] &= (1UL << tail) - 1;

                table.Run();

                var slowChanged = new ulong[chunks];
                for (int i = 0; i < capacity; i++)
                {
                    if (!Bits.Get(members, i)) continue;
                    int s = mapped ? map[i] : i;
                    if (s < 0) continue;
                    bool on = SlowFlag(row, s, lane, bytes + 1, sourceBits);
                    if (into == FlagInto.Words)
                    {
                        uint old = slowWords[i];
                        uint next = (old & ~row.Mask) | ((on ? row.On : row.Off) & row.Mask);
                        if (next != old) slowChanged[i >> 6] |= 1UL << (i & 63);
                        slowWords[i] = next;
                    }
                    else
                    {
                        ulong bit = 1UL << (i & 63);
                        ulong old = slowBits[i >> 6];
                        ulong next = on ? old | bit : old & ~bit;
                        if (next != old) slowChanged[i >> 6] |= bit;
                        slowBits[i >> 6] = next;
                    }
                }
                bool same = true;
                for (int i = 0; i < padded; i++) same &= slowWords[i] == *(uint*)(wordBytes + (long)i * wordStride);
                for (int c = 0; c < chunks; c++) same &= slowBits[c] == targetBits[c] && slowChanged[c] == changed[c];
                T.Check(same, tag + " frame " + frame + ": targets or changed bits differ");
            }
        }

        public static void Add_rows_match_the_slow_form()
        {
            ulong seed = 1300;
            foreach (int capacity in new[] { 64, 999, 4096 })
                foreach (bool mapped in new[] { false, true })
                    foreach (bool scalar in new[] { false, true })
                        foreach (int targetStride in new[] { 4, 16 })
                            AddStory(seed++, capacity, mapped, scalar, targetStride);
        }

        static void AddStory(ulong seed, int capacity, bool mapped, bool scalar, int targetStride)
        {
            var rng = new Rng(seed);
            int chunks = Bits.Words(capacity), padded = chunks * 64;
            float* gx = Native.New<float>(padded);
            float* gy = Native.New<float>(padded);
            float* force3 = Native.New<float>((long)padded * 3);
            byte* aos = targetStride == 4 ? null : Native.New<byte>((long)padded * targetStride);
            float* fx = aos != null ? (float*)aos : Native.New<float>(padded);
            float* fy = aos != null ? (float*)(aos + 4) : Native.New<float>(padded);
            float* fz = aos != null ? (float*)(aos + 8) : Native.New<float>(padded);
            ulong* membersA = Native.New<ulong>(chunks);
            ulong* membersB = Native.New<ulong>(chunks);
            int* map = mapped ? Native.New<int>(padded) : null;
            if (mapped)
                for (int i = 0; i < padded; i++) map[i] = rng.Range(0, 7) == 0 ? -1 : rng.Range(0, capacity);
            float[] sx = new float[padded], sy = new float[padded], sz = new float[padded];
            for (int i = 0; i < padded; i++) { At(fx, i, targetStride) = sx[i] = rng.Float(-1, 1); At(fy, i, targetStride) = sy[i] = rng.Float(-1, 1); At(fz, i, targetStride) = sz[i] = rng.Float(-1, 1); }

            using var table = new BindTable(capacity);
            table.Scalar = scalar;
            var gi = AddScaledRow.PlaneXZ(FloatSource.Dense(gx), FloatSource.Dense(gy), fx, fz, 0.37f, membersA);
            gi.Map = map;
            var tl = AddScaledRow.Vector3(FloatSource.Field(force3, 12), FloatSource.Field(force3 + 1, 12), FloatSource.Field(force3 + 2, 12), fx, fy, fz, 1f / 60f, membersB);
            gi.TargetStride = targetStride == 4 ? 0 : targetStride;
            tl.TargetStride = gi.TargetStride;
            table.AddVector(gi);
            table.AddVector(tl);
            string tag = "seed " + seed + (mapped ? " mapped" : "") + (scalar ? " scalar" : "") + " target stride " + targetStride;

            for (int frame = 0; frame < 10; frame++)
            {
                FillMembers(ref rng, membersA, capacity);
                FillMembers(ref rng, membersB, capacity);
                for (int i = 0; i < capacity; i++)
                {
                    gx[i] = rng.Float(-50, 50);
                    gy[i] = rng.Float(-50, 50);
                    force3[i * 3] = rng.Float(-9, 9);
                    force3[i * 3 + 1] = rng.Float(-9, 9);
                    force3[i * 3 + 2] = rng.Float(-9, 9);
                }
                table.Run();
                for (int i = 0; i < capacity; i++)
                {
                    if (Bits.Get(membersA, i))
                    {
                        int s = mapped ? map[i] : i;
                        if (s >= 0)
                        {
                            float px = gx[s] * 0.37f;
                            sx[i] = sx[i] + px;
                            float pz = gy[s] * 0.37f;
                            sz[i] = sz[i] + pz;
                        }
                    }
                    if (Bits.Get(membersB, i))
                    {
                        float k = 1f / 60f;
                        float a = force3[i * 3] * k;
                        sx[i] = sx[i] + a;
                        float b = force3[i * 3 + 1] * k;
                        sy[i] = sy[i] + b;
                        float c = force3[i * 3 + 2] * k;
                        sz[i] = sz[i] + c;
                    }
                }
                bool same = true;
                for (int i = 0; i < padded; i++) same &= SameBits(sx[i], At(fx, i, targetStride)) && SameBits(sy[i], At(fy, i, targetStride)) && SameBits(sz[i], At(fz, i, targetStride));
                T.Check(same, tag + " frame " + frame + ": forces differ");
            }
        }

        static ref float At(float* first, int index, int stride)
        {
            return ref *(float*)((byte*)first + (long)index * stride);
        }

        public static void Rows_run_in_table_order()
        {
            int capacity = 256;
            int* hurt = Native.New<int>(capacity);
            byte* dash = Native.New<byte>(capacity);
            uint* collidesWith = Native.New<uint>(capacity);
            ulong* members = Native.New<ulong>(4);
            ulong* dashers = Native.New<ulong>(4);
            Bits.SetRange(members, 0, capacity);
            const uint EnemyAttacks = 1u << 4;
            const uint Walls = 1u << 1;
            for (int i = 0; i < capacity; i++)
            {
                collidesWith[i] = 0xFFFFFFFFu;
                hurt[i] = i % 2;
                dash[i] = (byte)(i % 3 == 0 ? 1 : 0);
                if (i % 4 == 0) Bits.Set(dashers, i);
            }
            using var table = new BindTable(capacity);
            table.AddFlag(FlagSelectRow.LaneIntoWords(IntSource.Dense(hurt), 1, collidesWith, EnemyAttacks, EnemyAttacks, 0u, members));
            table.AddFlag(FlagSelectRow.BytesIntoWords(dash, 1, collidesWith, EnemyAttacks | Walls, 0u, EnemyAttacks | Walls, dashers));
            table.Run();
            bool same = true;
            for (int i = 0; i < capacity; i++)
            {
                uint expect = 0xFFFFFFFFu;
                if (hurt[i] == 0) expect &= ~EnemyAttacks;
                if (i % 4 == 0) expect = dash[i] != 0 ? expect & ~(EnemyAttacks | Walls) : expect | EnemyAttacks | Walls;
                same &= collidesWith[i] == expect;
            }
            T.Check(same, "the dash row runs after the hurtbox row and decides its own bits for its members");
            T.Check(collidesWith[0] == (0xFFFFFFFFu & ~(EnemyAttacks | Walls)), "a dashing body drops enemy attacks and walls");
            T.Check(collidesWith[2] == (0xFFFFFFFFu & ~EnemyAttacks), "a body with no hurtbox ignores enemy attacks");

            float* f = Native.New<float>(capacity);
            float* a = Native.New<float>(capacity);
            float* b = Native.New<float>(capacity);
            for (int i = 0; i < capacity; i++) { a[i] = 1e8f; b[i] = 1f; }
            using var adds = new BindTable(capacity);
            adds.AddVector(AddScaledRow.Vector3(FloatSource.Dense(a), default, default, f, null, null, 1f, members));
            adds.AddVector(AddScaledRow.Vector3(FloatSource.Dense(b), default, default, f, null, null, 1f, members));
            adds.AddVector(AddScaledRow.Vector3(FloatSource.Dense(a), default, default, f, null, null, -1f, members));
            adds.Run();
            T.Check(f[10] == 0f, "1e8 + 1 - 1e8 in table order is 0 in float: the order is fixed, got " + f[10]);
        }

        public static void An_unused_row_touches_nothing()
        {
            int capacity = 1 << 20, chunks = capacity >> 6;
            int* lane = Native.New<int>(capacity);
            float* target = Native.New<float>(capacity);
            uint* words = Native.New<uint>(capacity);
            ulong* none = Native.New<ulong>(chunks);
            for (int i = 0; i < capacity; i++) { lane[i] = 5; target[i] = 3f; words[i] = 9u; }
            using var table = new BindTable(capacity);
            table.AddLane(LaneToFloatRow.Linear(IntSource.Dense(lane), target, none, 1f));
            table.AddFlag(FlagSelectRow.LaneIntoWords(IntSource.Dense(lane), 1, words, 0xFFu, 1u, 2u, none));
            table.AddVector(AddScaledRow.Vector3(FloatSource.Dense(target), default, default, target, null, null, 1f, none));
            table.Run();
            T.Check(table.Touched == 0, "rows with no members touch no body, touched " + table.Touched);
            bool untouched = true;
            for (int i = 0; i < capacity; i++) untouched &= target[i] == 3f && words[i] == 9u;
            T.Check(untouched, "no body changed");
            using var empty = new BindTable(capacity);
            empty.Run();
            T.Check(empty.Touched == 0, "an empty table does nothing");
        }

        public static void Vector_and_scalar_paths_give_the_same_bits()
        {
            int capacity = 4096, chunks = 64;
            ulong hashVector = 0, hashScalar = 0;
            foreach (bool scalar in new[] { false, true })
            {
                var rng = new Rng(77);
                int* lane = Native.New<int>(capacity);
                float* target = Native.New<float>(capacity);
                ulong* members = Native.New<ulong>(chunks);
                Bits.SetRange(members, 0, capacity);
                for (int i = 0; i < capacity; i++) lane[i] = rng.Range(int.MinValue / 2, int.MaxValue / 2);
                using var table = new BindTable(capacity);
                table.Scalar = scalar;
                var row = LaneToFloatRow.Reciprocal(IntSource.Dense(lane), target, members, 1.000001f);
                table.AddLane(row);
                var lin = LaneToFloatRow.Linear(IntSource.Dense(lane), Native.New<float>(capacity), members, -3.3e-7f, -0f);
                table.AddLane(lin);
                table.Run();
                ulong h = 14695981039346656037UL;
                for (int i = 0; i < capacity; i++) { h ^= (uint)BitConverter.SingleToInt32Bits(target[i]); h *= 1099511628211UL; }
                float* t2 = table.Lane(1).Target;
                for (int i = 0; i < capacity; i++) { h ^= (uint)BitConverter.SingleToInt32Bits(t2[i]); h *= 1099511628211UL; }
                if (scalar) hashScalar = h; else hashVector = h;
            }
            T.Check(hashVector == hashScalar, "digest " + hashVector.ToString("X16") + " vector against " + hashScalar.ToString("X16") + " scalar");
        }

        public static void Warm_runs_allocate_nothing()
        {
            int capacity = 65536, chunks = capacity >> 6;
            int* lane = Native.New<int>(capacity);
            byte* flag = Native.New<byte>(capacity);
            float* mass = Native.New<float>(capacity);
            float* fx = Native.New<float>(capacity);
            float* gx = Native.New<float>(capacity);
            uint* filter = Native.New<uint>(capacity);
            ulong* enabled = Native.New<ulong>(chunks);
            ulong* members = Native.New<ulong>(chunks);
            ulong* dirty = Native.New<ulong>(chunks);
            Bits.SetRange(members, 0, capacity - 100);
            using var table = new BindTable(capacity);
            var m = LaneToFloatRow.Reciprocal(IntSource.Dense(lane), mass, members, 0.001f);
            m.Dirty = dirty;
            table.AddLane(m);
            table.AddFlag(FlagSelectRow.BytesIntoWords(flag, 1, filter, 0xF0u, 0x10u, 0x20u, members));
            table.AddFlag(FlagSelectRow.LaneIntoBits(IntSource.Dense(lane), 1, enabled, members));
            table.AddVector(AddScaledRow.PlaneXZ(FloatSource.Dense(gx), FloatSource.Dense(gx), fx, fx, 0.5f, members));
            for (int i = 0; i < 20; i++) table.Run();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++) { lane[i * 7] = i; flag[i * 3] ^= 1; table.Run(); }
            long after = GC.GetAllocatedBytesForCurrentThread();
            T.Check(after - before == 0, "warm runs allocated " + (after - before) + " B");
        }

        public static void A_rewind_and_replay_lands_on_the_same_columns()
        {
            int capacity = 2048, chunks = 32;
            int* lane = Native.New<int>(capacity);
            float* column = Native.New<float>(capacity);
            ulong* members = Native.New<ulong>(chunks);
            Bits.SetRange(members, 0, capacity);
            int[][] laneAt = new int[40][];
            float[][] columnAt = new float[40][];
            var rng = new Rng(4242);
            using var table = new BindTable(capacity);
            table.AddLane(LaneToFloatRow.Reciprocal(IntSource.Dense(lane), column, members, 0.01f));
            for (int f = 0; f < 40; f++)
            {
                for (int k = 0; k < 50; k++) lane[rng.Range(0, capacity)] = rng.Range(0, 30000);
                table.Run();
                laneAt[f] = new int[capacity];
                columnAt[f] = new float[capacity];
                for (int i = 0; i < capacity; i++) { laneAt[f][i] = lane[i]; columnAt[f][i] = column[i]; }
            }
            for (int i = 0; i < capacity; i++) { lane[i] = laneAt[10][i]; column[i] = columnAt[10][i]; }
            table.Reprime();
            var replay = new Rng(4242);
            for (int f = 0; f <= 10; f++)
                for (int k = 0; k < 50; k++) { replay.Range(0, capacity); replay.Range(0, 30000); }
            for (int f = 11; f < 40; f++)
            {
                for (int k = 0; k < 50; k++) lane[replay.Range(0, capacity)] = replay.Range(0, 30000);
                table.Run();
            }
            bool same = true;
            for (int i = 0; i < capacity; i++) same &= SameBits(column[i], columnAt[39][i]);
            T.Check(same, "lanes and columns restored to frame 10, Reprime, replay to frame 39: the straight run's columns, with no table capture");
        }

        public static void Bad_rows_are_refused_with_a_reason()
        {
            int* lane = Native.New<int>(64);
            float* target = Native.New<float>(64);
            ulong* members = Native.New<ulong>(1);
            using var table = new BindTable(64, 1, 1, 1);
            Refuses(() => table.AddLane(LaneToFloatRow.Linear(default, target, members, 1f)), "a lane row needs a source");
            Refuses(() => table.AddLane(LaneToFloatRow.Linear(IntSource.Dense(lane), null, members, 1f)), "a lane row needs a target");
            Refuses(() => { var r = LaneToFloatRow.Linear(IntSource.Dense(lane), target, members, 1f); r.Min = 2f; r.Max = 1f; table.AddLane(r); }, "Min <= Max");
            Refuses(() => table.AddFlag(FlagSelectRow.LaneIntoWords(IntSource.Dense(lane), 1, null, 1u, 1u, 0u, members)), "into words needs the words");
            Refuses(() => table.AddFlag(FlagSelectRow.BytesIntoBits(null, 1, (ulong*)target, members)), "from bytes needs bytes");
            Refuses(() => table.AddVector(AddScaledRow.Vector3(default, default, default, target, null, null, 1f, members)), "at least one source");
            table.AddLane(LaneToFloatRow.Linear(IntSource.Dense(lane), target, members, 1f));
            Refuses(() => table.AddLane(LaneToFloatRow.Linear(IntSource.Dense(lane), target, members, 1f)), "holds 1 lane rows");
            Refuses(() => new BindTable(0), "capacity");
        }

        public static void The_table_reads_back_as_text()
        {
            int capacity = 100;
            int* mass = Native.New<int>(128);
            byte* hurt = Native.New<byte>(128);
            uint* filter = Native.New<uint>(128);
            float* inverseMass = Native.New<float>(128);
            float* gx = Native.New<float>(128);
            float* fx = Native.New<float>(128);
            float* fz = Native.New<float>(128);
            ulong* members = Native.New<ulong>(2);
            Bits.SetRange(members, 0, 70);
            using var table = new BindTable(capacity);
            table.AddLane(LaneToFloatRow.Reciprocal(IntSource.Dense(mass), inverseMass, members, 0.001f), "inverse mass from sv Mass");
            table.AddFlag(FlagSelectRow.BytesIntoWords(hurt, 1, filter, 0x10u, 0x10u, 0u, members), "hurtbox from tl span");
            table.AddVector(AddScaledRow.PlaneXZ(FloatSource.Dense(gx), FloatSource.Dense(gx), fx, fz, 0.5f, members), "Gi push");
            string text = table.Describe();
            string expect =
                "bind table: 100 bodies in 2 chunks of 64, rows run in this order\n" +
                "lane 0 inverse mass from sv Mass: target = 1 / (lane * 0.001), 0 when not above 0, clamped to [0, max], written only when the lane changed, members 70\n" +
                "flag 0 hurtbox from tl span: on when byte (stride 1) != 0; word bits 0x00000010 become 0x00000010 when on, 0x00000000 when off, members 70\n" +
                "vector 0 Gi push: x += source * 0.5, z += source * 0.5, members 70\n";
            T.Check(text == expect, "dump reads:\n" + text);
        }

        struct BodyLikePy
        {
            public float PositionX, PositionY, PositionZ;
            public float RotationX, RotationY, RotationZ, RotationW;
            public int Shape;
            public uint BelongsTo;
            public uint CollidesWith;
            public int GroupIndex;
            public uint Mode;
            public ushort Material;
            public ushort Flags;
            public ulong User;
        }

        struct MotionLikePy
        {
            public float LinearX, LinearY, LinearZ;
            public float AngularX, AngularY, AngularZ;
            public float InverseMass;
            public float GravityFactor;
        }

        public static void Rows_write_straight_into_an_array_of_body_structs()
        {
            const uint NoGravity = 1u;
            const uint EnemyAttacks = 1u << 4;
            int capacity = 300, chunks = Bits.Words(capacity), padded = chunks * 64;
            BodyLikePy* bodies = Native.New<BodyLikePy>(padded);
            MotionLikePy* motions = Native.New<MotionLikePy>(padded);
            int* svMass = Native.New<int>(padded);
            byte* tlFlying = Native.New<byte>(padded + 64);
            byte* tlHurtbox = Native.New<byte>(padded + 64);
            float* giX = Native.New<float>(padded);
            float* giY = Native.New<float>(padded);
            int* bodyToSvSlot = Native.New<int>(padded);
            ulong* members = Native.New<ulong>(chunks);
            Bits.SetRange(members, 0, capacity);
            for (int i = 0; i < padded; i++)
            {
                bodies[i] = new BodyLikePy
                {
                    PositionX = 1f, PositionY = 2f, PositionZ = 3f,
                    RotationX = 0f, RotationY = 0f, RotationZ = 0f, RotationW = 1f,
                    Shape = 7, BelongsTo = 0x3u, CollidesWith = 0xFFFFFFFFu, GroupIndex = -2, Mode = 0u,
                    Material = 5, Flags = 9, User = (ulong)i,
                };
                motions[i] = new MotionLikePy
                {
                    LinearX = 0f, LinearY = 4f, LinearZ = 0f,
                    AngularX = 0.1f, AngularY = 0.2f, AngularZ = 0.3f,
                    InverseMass = 0f, GravityFactor = 1f,
                };
                bodyToSvSlot[i] = i < capacity ? capacity - 1 - i : -1;
                svMass[i] = 1000 * (i + 1);
                tlFlying[i] = (byte)(i % 5 == 0 ? 1 : 0);
                tlHurtbox[i] = (byte)(i % 2);
                giX[i] = i;
                giY[i] = -i;
            }
            using var table = new BindTable(capacity);
            var mass = LaneToFloatRow.Reciprocal(IntSource.Dense(svMass), &motions[0].InverseMass, members, 0.001f);
            mass.TargetStride = sizeof(MotionLikePy);
            mass.Map = bodyToSvSlot;
            table.AddLane(mass, "inverse mass from sv slot of each body");
            var flying = FlagSelectRow.BytesIntoWords(tlFlying, 1, &bodies[0].Mode, NoGravity, NoGravity, 0u, members);
            flying.WordStride = sizeof(BodyLikePy);
            table.AddFlag(flying, "flying span turns gravity off");
            var hurt = FlagSelectRow.BytesIntoWords(tlHurtbox, 1, &bodies[0].CollidesWith, EnemyAttacks, EnemyAttacks, 0u, members);
            hurt.WordStride = sizeof(BodyLikePy);
            table.AddFlag(hurt, "hurtbox span");
            var push = AddScaledRow.PlaneXZ(FloatSource.Dense(giX), FloatSource.Dense(giY), &motions[0].LinearX, &motions[0].LinearZ, 0.5f, members);
            push.TargetStride = sizeof(MotionLikePy);
            table.AddVector(push, "Gi push into velocity");
            table.Run();
            bool same = true;
            for (int i = 0; i < capacity; i++)
            {
                int s = capacity - 1 - i;
                float x = (float)(1000 * (s + 1)) * 0.001f;
                same &= SameBits(motions[i].InverseMass, 1f / x);
                same &= bodies[i].Mode == (i % 5 == 0 ? NoGravity : 0u);
                same &= bodies[i].CollidesWith == (i % 2 == 1 ? 0xFFFFFFFFu : ~EnemyAttacks);
                same &= motions[i].LinearX == i * 0.5f && motions[i].LinearZ == -i * 0.5f && motions[i].LinearY == 4f;
                same &= bodies[i].User == (ulong)i && bodies[i].BelongsTo == 0x3u && bodies[i].GroupIndex == -2 && bodies[i].Shape == 7;
                same &= bodies[i].PositionX == 1f && bodies[i].PositionY == 2f && bodies[i].PositionZ == 3f && bodies[i].RotationW == 1f;
                same &= bodies[i].RotationX == 0f && bodies[i].RotationY == 0f && bodies[i].RotationZ == 0f && bodies[i].Material == 5 && bodies[i].Flags == 9;
                same &= motions[i].GravityFactor == 1f && motions[i].AngularX == 0.1f && motions[i].AngularY == 0.2f && motions[i].AngularZ == 0.3f;
            }
            for (int i = capacity; i < padded; i++) same &= motions[i].InverseMass == 0f && bodies[i].Mode == 0u;
            T.Check(same, "each row wrote only its own field of each struct");
        }

        static void Refuses(Action add, string reason)
        {
            try
            {
                add();
                T.Check(false, "accepted a row that should be refused: " + reason);
            }
            catch (ArgumentException e)
            {
                T.Check(e.Message.Contains(reason) || e is ArgumentOutOfRangeException, "refused with '" + e.Message + "', expected '" + reason + "'");
            }
            catch (InvalidOperationException e)
            {
                T.Check(e.Message.Contains(reason), "refused with '" + e.Message + "', expected '" + reason + "'");
            }
        }
    }
}
