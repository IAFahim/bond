using System;
using System.Diagnostics;
using System.IO;
using Py;

namespace Bond.Elements.Sample
{
    static class Bench
    {
        public static int Run(string packs)
        {
            string law = File.ReadAllText(Path.Combine(packs, "elements.sv.json"));
            var materials = ElementsJson.Materials(File.ReadAllText(Path.Combine(packs, "materials.json")));
            var tuning = ElementsJson.Tuning(File.ReadAllText(Path.Combine(packs, "glue.json")));
            Console.WriteLine("elements bench: grass field with one lit torch and wind, 120 warm-up frames, then the mean of 300 frames");
            double unused = Measure(law, materials, tuning, 0, out long unusedBytes);
            Console.WriteLine("  unused (no element things)  " + unused.ToString("F0").PadLeft(8) + " ns/frame   " + unusedBytes + " B allocated");
            bool clean = unusedBytes == 0;
            foreach (int n in new[] { 1000, 10000 })
            {
                double ns = Measure(law, materials, tuning, n, out long bytes);
                clean &= bytes == 0;
                Console.WriteLine("  " + n.ToString().PadLeft(6) + " things                " + (ns / 1000.0).ToString("F1").PadLeft(8) + " us/frame   " + (ns / n).ToString("F1").PadLeft(6) + " ns/thing   " + bytes + " B allocated");
            }

            return clean ? 0 : 1;
        }

        static double Measure(string law, System.Collections.Generic.List<ElementsMaterial> materials, ElementsTuning tuning, int count, out long bytes)
        {
            var scene = new ElementsScene { Gravity = new V3(0f, -9.81f, 0f) };
            int side = (int)Math.Ceiling(Math.Sqrt(count));
            int power = side <= 32 ? 6 : 8;
            float size = (1 << power) * 0.5f;
            scene.GridPower = power;
            scene.GridX = 0f;
            scene.GridZ = 0f;
            scene.GridSize = size;
            scene.GroundHalfSize = size * 0.5f;
            scene.Wind.Add(new WindVolume { Region = new Aabb(new V3(-2f, -1f, -2f), new V3(size, 12f, size)), Velocity = new V3(4f, 0f, 0f), Drag = 0.4f, Filter = Filter.Default });
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side && scene.Things.Count < count - 1; x++)
                    scene.Things.Add(new ElementsThing { Name = "g." + x + "." + z, Group = "grass", Material = "grass", Position = new V3(x + 0.5f, 0.05f, z + 0.5f), HalfSize = new V3(0.5f, 0.05f, 0.5f) });
            if (side > 0)
            {
                scene.Things.Add(new ElementsThing { Name = "torch", Group = "torch", Material = "wood", Position = new V3(2f, 0.6f, side * 0.5f), HalfSize = new V3(0.1f, 0.5f, 0.1f), Solid = true });
                scene.Script.Add(new ElementsCommand { Frame = 1, Verb = "light", Target = "torch", Amount = 600 });
            }

            using var session = new ElementsSession(law, materials, tuning, scene);
            session.Run(120);
            var watch = new Stopwatch();
            long before = GC.GetAllocatedBytesForCurrentThread();
            watch.Start();
            session.Run(300);
            watch.Stop();
            bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (session.Count != count || session.Frame != 420 || session.AdmitRefusals != 0 || session.Sv.Dropped != 0)
                throw new InvalidOperationException("The benchmark did not run the full workload");
            if (count > 0 && (session.FlagsOf(session.RowOf("g.3." + (side / 2))) & (ElementsSession.Burning | ElementsSession.Charred)) == 0)
                throw new InvalidOperationException("The benchmark torch failed to spread fire");
            return watch.Elapsed.TotalMilliseconds * 1e6 / 300.0;
        }
    }
}
