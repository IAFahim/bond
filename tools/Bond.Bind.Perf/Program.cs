using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Bond.Bind.Perf
{
    unsafe sealed class World
    {
        public readonly int Bodies, Chunks;
        public int* MassGrams;
        public int* FrictionMilli;
        public byte* HurtboxOn;
        public int* Active;
        public float* GradX;
        public float* GradY;
        public float* TlForce;
        public float* InverseMass;
        public float* Friction;
        public uint* CollidesWith;
        public ulong* Enabled;
        public float* ForceX;
        public float* ForceY;
        public float* ForceZ;
        public ulong* Members;
        public ulong* Dirty;
        public ulong* Changed;
        public ulong* None;
        ulong rng = 0x9E3779B97F4A7C15UL;

        public World(int bodies)
        {
            Bodies = bodies;
            Chunks = Bits.Words(bodies);
            long n = (long)Chunks * 64;
            MassGrams = (int*)BindMemory.Alloc(n * 4);
            FrictionMilli = (int*)BindMemory.Alloc(n * 4);
            HurtboxOn = (byte*)BindMemory.Alloc(n);
            Active = (int*)BindMemory.Alloc(n * 4);
            GradX = (float*)BindMemory.Alloc(n * 4);
            GradY = (float*)BindMemory.Alloc(n * 4);
            TlForce = (float*)BindMemory.Alloc(n * 12);
            InverseMass = (float*)BindMemory.Alloc(n * 4);
            Friction = (float*)BindMemory.Alloc(n * 4);
            CollidesWith = (uint*)BindMemory.Alloc(n * 4);
            Enabled = (ulong*)BindMemory.Alloc(Chunks * 8L);
            ForceX = (float*)BindMemory.Alloc(n * 4);
            ForceY = (float*)BindMemory.Alloc(n * 4);
            ForceZ = (float*)BindMemory.Alloc(n * 4);
            Members = (ulong*)BindMemory.Alloc(Chunks * 8L);
            Dirty = (ulong*)BindMemory.Alloc(Chunks * 8L);
            Changed = (ulong*)BindMemory.Alloc(Chunks * 8L);
            None = (ulong*)BindMemory.Alloc(Chunks * 8L);
            for (long i = 0; i < n; i++)
            {
                MassGrams[i] = 50000 + (int)(Next() % 50000);
                FrictionMilli[i] = 300 + (int)(Next() % 700);
                HurtboxOn[i] = (byte)(Next() & 1);
                Active[i] = (int)(Next() % 4 != 0 ? 1 : 0);
                GradX[i] = (float)(Next() % 2000) * 0.01f - 10f;
                GradY[i] = (float)(Next() % 2000) * 0.01f - 10f;
                TlForce[i * 3] = 1f;
                TlForce[i * 3 + 1] = -2f;
                TlForce[i * 3 + 2] = 0.5f;
                CollidesWith[i] = 0xFFFFFFFFu;
            }
        }

        public ulong Next()
        {
            rng ^= rng >> 12;
            rng ^= rng << 25;
            rng ^= rng >> 27;
            return rng * 0x2545F4914F6CDD1DUL;
        }

        public void SetMembers(string shape)
        {
            for (int c = 0; c < Chunks; c++)
                Members[c] = shape == "all" ? ulong.MaxValue : shape == "half" ? (c % 2 == 0 ? ulong.MaxValue : 0UL) : (c % 100 == 0 ? ulong.MaxValue : 0UL);
            int tail = Bodies & 63;
            if (tail != 0) Members[Chunks - 1] &= (1UL << tail) - 1;
        }

        public void Churn(int changes)
        {
            for (int k = 0; k < changes; k++)
            {
                int i = (int)(Next() % (ulong)Bodies);
                MassGrams[i] = 50000 + (int)(Next() % 50000);
                HurtboxOn[i] ^= 1;
            }
            BindMemory.Clear(Dirty, Chunks * 8L);
            BindMemory.Clear(Changed, Chunks * 8L);
        }

        public BindTable Table(bool scalar, bool unused)
        {
            ulong* m = unused ? None : Members;
            var table = new BindTable(Bodies);
            table.Scalar = scalar;
            var mass = LaneToFloatRow.Reciprocal(IntSource.Dense(MassGrams), InverseMass, m, 0.001f);
            mass.Dirty = Dirty;
            table.AddLane(mass);
            var friction = LaneToFloatRow.Linear(IntSource.Dense(FrictionMilli), Friction, m, 0.001f);
            friction.Max = 1f;
            table.AddLane(friction);
            var hurt = FlagSelectRow.BytesIntoWords(HurtboxOn, 1, CollidesWith, 1u << 4, 1u << 4, 0u, m);
            hurt.Changed = Changed;
            table.AddFlag(hurt);
            table.AddFlag(FlagSelectRow.LaneIntoBits(IntSource.Dense(Active), 1, Enabled, m));
            table.AddVector(AddScaledRow.PlaneXZ(FloatSource.Dense(GradX), FloatSource.Dense(GradY), ForceX, ForceZ, 0.5f, m));
            table.AddVector(AddScaledRow.Vector3(FloatSource.Field(TlForce, 12), FloatSource.Field(TlForce + 1, 12), FloatSource.Field(TlForce + 2, 12), ForceX, ForceY, ForceZ, 1f / 60f, m));
            return table;
        }

        public void ClearOutputs()
        {
            long n = (long)Chunks * 64;
            BindMemory.Clear(InverseMass, n * 4);
            BindMemory.Clear(Friction, n * 4);
            BindMemory.Clear(ForceX, n * 4);
            BindMemory.Clear(ForceY, n * 4);
            BindMemory.Clear(ForceZ, n * 4);
            BindMemory.Clear(Enabled, Chunks * 8L);
            for (long i = 0; i < n; i++) CollidesWith[i] = 0xFFFFFFFFu;
        }

        public ulong Digest()
        {
            ulong h = 14695981039346656037UL;
            long n = (long)Chunks * 64;
            for (long i = 0; i < n; i++)
            {
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(InverseMass[i])) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(Friction[i])) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(ForceX[i])) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(ForceY[i])) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(ForceZ[i])) * 1099511628211UL;
                h = (h ^ CollidesWith[i]) * 1099511628211UL;
            }
            for (int c = 0; c < Chunks; c++) h = (h ^ Enabled[c]) * 1099511628211UL;
            return h;
        }

        public void Naive()
        {
            for (int i = 0; i < Bodies; i++)
            {
                if ((Members[i >> 6] & (1UL << (i & 63))) == 0) continue;
                float x = (float)MassGrams[i] * 0.001f;
                InverseMass[i] = x > 0f ? 1f / x : 0f;
                float f = (float)FrictionMilli[i] * 0.001f;
                Friction[i] = f > 1f ? 1f : f;
                CollidesWith[i] = HurtboxOn[i] != 0 ? CollidesWith[i] | (1u << 4) : CollidesWith[i] & ~(1u << 4);
                ulong bit = 1UL << (i & 63);
                Enabled[i >> 6] = Active[i] >= 1 ? Enabled[i >> 6] | bit : Enabled[i >> 6] & ~bit;
                ForceX[i] += GradX[i] * 0.5f;
                ForceZ[i] += GradY[i] * 0.5f;
                ForceX[i] += TlForce[i * 3] * (1f / 60f);
                ForceY[i] += TlForce[i * 3 + 1] * (1f / 60f);
                ForceZ[i] += TlForce[i * 3 + 2] * (1f / 60f);
            }
        }
    }

    static unsafe class Program
    {
        static int Main(string[] args)
        {
            int[] sizes = args.Length > 0 ? Array.ConvertAll(args[0].Split(','), int.Parse) : new[] { 1 << 20, 4 << 20 };
            int pairs = args.Length > 1 ? int.Parse(args[1]) : 15;
            Console.WriteLine("Bond.Bind.Perf: 6 rows per frame (inverse mass, friction, hurtbox filter, enabled bit, Gi push, tl force), 1% of bodies change mass and hurtbox each frame");
            Console.WriteLine("cores " + Environment.ProcessorCount + ", " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + ", vector " + System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated);
            int failures = 0;
            foreach (int bodies in sizes)
            {
                var world = new World(bodies);
                foreach (string shape in new[] { "all", "half", "sparse" })
                {
                    world.SetMembers(shape);
                    failures += Verify(world) ? 0 : 1;
                    if (shape == "all") { Breakdown(world, pairs); StructLayout(world, pairs); }
                    using var vector = world.Table(false, false);
                    using var scalar = world.Table(true, false);
                    using var unused = world.Table(false, true);
                    var ta = new List<double>(pairs);
                    var tb = new List<double>(pairs);
                    var tn = new List<double>(pairs);
                    var tu = new List<double>(pairs);
                    int changes = bodies / 100;
                    for (int w = 0; w < 3; w++) { world.Churn(changes); vector.Run(); scalar.Run(); world.Naive(); unused.Run(); }
                    long alloc = GC.GetAllocatedBytesForCurrentThread();
                    for (int p = 0; p < pairs; p++)
                    {
                        world.Churn(changes);
                        bool vectorFirst = (p & 1) == 0;
                        if (vectorFirst) { ta.Add(Time(vector)); world.Churn(changes); tb.Add(Time(scalar)); }
                        else { tb.Add(Time(scalar)); world.Churn(changes); ta.Add(Time(vector)); }
                        world.Churn(changes);
                        long t0 = Stopwatch.GetTimestamp();
                        world.Naive();
                        tn.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                        tu.Add(Time(unused));
                    }
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - alloc;
                    long touched = vector.Touched / 6;
                    double a = Median(ta), b = Median(tb), n = Median(tn), u = Median(tu);
                    Console.WriteLine(
                        (bodies / 1048576.0).ToString("0.#") + "M bodies, " + shape.PadRight(6) + " members " + touched.ToString("N0").PadLeft(10)
                        + " | vector " + a.ToString("0.000") + " ms (" + Per(a, touched) + " ns/body, " + Per(a, touched * 6) + " ns/body-row)"
                        + " | scalar " + b.ToString("0.000") + " ms"
                        + " | hand loop " + n.ToString("0.000") + " ms"
                        + " | unused rows " + u.ToString("0.000") + " ms"
                        + " | warm alloc " + allocated + " B");
                }
            }
            Console.WriteLine(failures == 0 ? "vector, scalar and hand loop agree bit for bit before timing" : failures + " layouts disagreed");
            return failures == 0 ? 0 : 1;
        }

        static void Breakdown(World world, int pairs)
        {
            string[] names = { "inverse mass, gated", "friction, gated", "hurtbox into filter", "enabled bit", "Gi push", "tl force" };
            var line = new System.Text.StringBuilder("  per row, all members:");
            for (int r = 0; r < 6; r++)
            {
                using var table = world.Table(false, false);
                using var one = new BindTable(world.Bodies);
                if (r < 2) one.AddLane(table.Lane(r));
                else if (r < 4) one.AddFlag(table.Flag(r - 2));
                else one.AddVector(table.Vector(r - 4));
                var ts = new List<double>(pairs);
                for (int w = 0; w < 3; w++) { world.Churn(world.Bodies / 100); one.Run(); }
                for (int p = 0; p < pairs; p++) { world.Churn(world.Bodies / 100); ts.Add(Time(one)); }
                double ms = Median(ts);
                line.Append(" " + names[r] + " " + (ms * 1e6 / world.Bodies).ToString("0.00") + " ns;");
            }
            world.ClearOutputs();
            Console.WriteLine(line.ToString());
            long bytes = (long)world.Bodies * 64;
            byte* a = (byte*)BindMemory.Alloc(bytes);
            byte* b = (byte*)BindMemory.Alloc(bytes);
            BindMemory.Clear(a, bytes);
            BindMemory.Clear(b, bytes);
            var cs = new List<double>(pairs);
            for (int p = 0; p < pairs; p++)
            {
                long t0 = Stopwatch.GetTimestamp();
                Buffer.MemoryCopy(a, b, bytes, bytes);
                cs.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            }
            double copy = Median(cs);
            Console.WriteLine("  machine: copying 64 B per body takes " + (copy * 1e6 / world.Bodies).ToString("0.00") + " ns/body (" + (2.0 * bytes / (copy * 1e6)).ToString("0.0") + " GB/s read+write)");
            BindMemory.Free(a);
            BindMemory.Free(b);
        }

        unsafe struct BodyStruct
        {
            public fixed byte PoseShapeBelongsTo[36];
            public uint CollidesWith;
            public fixed byte GroupIndex[4];
            public uint Mode;
            public fixed byte MaterialFlagsUser[16];
        }

        unsafe struct MotionStruct
        {
            public float LinearX;
            public fixed byte LinearY[4];
            public float LinearZ;
            public fixed byte AngularCenterOfMassInertia[52];
            public float InverseMass;
            public fixed byte DampingGravityExpansionSpeed[20];
        }

        static void StructLayout(World world, int pairs)
        {
            long n = (long)world.Chunks * 64;
            BodyStruct* bodies = (BodyStruct*)BindMemory.Alloc(n * sizeof(BodyStruct));
            MotionStruct* motions = (MotionStruct*)BindMemory.Alloc(n * sizeof(MotionStruct));
            BindMemory.Clear(bodies, n * sizeof(BodyStruct));
            BindMemory.Clear(motions, n * sizeof(MotionStruct));
            using var table = new BindTable(world.Bodies);
            var mass = LaneToFloatRow.Reciprocal(IntSource.Dense(world.MassGrams), &motions[0].InverseMass, world.Members, 0.001f);
            mass.TargetStride = sizeof(MotionStruct);
            table.AddLane(mass);
            var hurt = FlagSelectRow.BytesIntoWords(world.HurtboxOn, 1, &bodies[0].CollidesWith, 1u << 4, 1u << 4, 0u, world.Members);
            hurt.WordStride = sizeof(BodyStruct);
            table.AddFlag(hurt);
            var flying = FlagSelectRow.LaneIntoWords(IntSource.Dense(world.Active), 1, &bodies[0].Mode, 1u, 0u, 1u, world.Members);
            flying.WordStride = sizeof(BodyStruct);
            table.AddFlag(flying);
            var push = AddScaledRow.PlaneXZ(FloatSource.Dense(world.GradX), FloatSource.Dense(world.GradY), &motions[0].LinearX, &motions[0].LinearZ, 0.5f, world.Members);
            push.TargetStride = sizeof(MotionStruct);
            table.AddVector(push);
            var ts = new List<double>(pairs);
            for (int w = 0; w < 3; w++) { world.Churn(world.Bodies / 100); table.Run(); }
            for (int p = 0; p < pairs; p++) { world.Churn(world.Bodies / 100); ts.Add(Time(table)); }
            double ms = Median(ts);
            Console.WriteLine("  into py-shaped structs (" + sizeof(BodyStruct) + " B body, " + sizeof(MotionStruct) + " B motion), 4 rows: inverse mass, hurtbox filter, gravity mode bit, Gi push into velocity: " + ms.ToString("0.000") + " ms, " + (ms * 1e6 / world.Bodies).ToString("0.00") + " ns/body");
            BindMemory.Free(bodies);
            BindMemory.Free(motions);
        }

        static string Per(double ms, long n) { return n == 0 ? "-" : (ms * 1e6 / n).ToString("0.00"); }

        static double Time(BindTable table)
        {
            long t0 = Stopwatch.GetTimestamp();
            table.Run();
            return Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }

        static double Median(List<double> xs)
        {
            xs.Sort();
            return xs[xs.Count / 2];
        }

        static bool Verify(World world)
        {
            ulong[] digests = new ulong[3];
            for (int k = 0; k < 3; k++)
            {
                world.ClearOutputs();
                if (k == 2) world.Naive();
                else
                {
                    using var table = world.Table(k == 1, false);
                    table.Run();
                }
                digests[k] = world.Digest();
            }
            world.ClearOutputs();
            return digests[0] == digests[1] && digests[1] == digests[2];
        }
    }
}
