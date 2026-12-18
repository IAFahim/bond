using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Bond;
using Py;
using Sv.Bond;
using PyWorld = global::Py.World;

namespace Py.Bridge.Perf
{
    static unsafe class Program
    {
        static ulong rng = 0x9E3779B97F4A7C15UL;
        static int Spread = 20;

        static ulong Next()
        {
            rng ^= rng << 13;
            rng ^= rng >> 7;
            rng ^= rng << 17;
            return rng;
        }

        static double Median(List<double> xs)
        {
            xs.Sort();
            return xs[xs.Count / 2];
        }

        static int Main(string[] args)
        {
            string only = args.Length > 0 ? args[0] : "all";
            if (only == "all" || only == "translate") { Translate(1 << 20, 1 << 20); Spread = 2; Translate(1 << 20, 1 << 20); Spread = 20; }
            if (only == "all" || only == "step") Step(65536, 16);
            if (only == "all" || only == "snapshot") { Snapshot(4096); Snapshot(262144); }
            return 0;
        }

        static void Translate(int bodies, int count)
        {
            var events = (ContactEvent*)NativeMemory.AlignedAlloc((nuint)count * (nuint)sizeof(ContactEvent), 64);
            var links = (PyLink*)NativeMemory.AlignedAlloc((nuint)bodies * (nuint)sizeof(PyLink), 64);
            for (int i = 0; i < bodies; i++)
            {
                links[i] = PyLink.None;
                if ((Next() & 1) == 0) links[i].Slot = (uint)i;
                if ((Next() & 7) == 0) links[i].Tag = (ushort)(Next() & 1023);
            }
            for (int i = 0; i < count; i++)
            {
                int a = (int)((long)i * bodies / count), b = (int)(Next() % (ulong)bodies);
                ulong k = Next() % (ulong)Spread;
                events[i] = new ContactEvent { BodyA = Math.Min(a, b), BodyB = Math.Max(a, b), Kind = k == 0 ? ContactKind.Enter : k == 1 ? ContactKind.Leave : ContactKind.Stay, IsTrigger = (byte)(Next() & 1) };
            }
            new Span<ContactEvent>(events, count).Sort((x, y) => x.BodyA != y.BodyA ? x.BodyA.CompareTo(y.BodyA) : x.BodyB.CompareTo(y.BodyB));
            var index = (int*)NativeMemory.AlignedAlloc((nuint)count * sizeof(int), 64);
            int changes = 0;
            for (int i = 0; i < count; i++)
                if (events[i].Kind != ContactKind.Stay) index[changes++] = i;
            var fast = new List<Edge>(1024);
            var slow = new List<Edge>(1024);
            var indexed = new List<Edge>(1024);
            PyEdges.Translate(events, index, changes, links, bodies, indexed);
            PyEdges.Translate(events, count, links, bodies, fast);
            Baseline(events, count, links, bodies, slow);
            if (fast.Count != slow.Count || indexed.Count != slow.Count) throw new InvalidOperationException("count");
            for (int i = 0; i < fast.Count; i++)
                if (!fast[i].Equals(slow[i]) || !indexed[i].Equals(slow[i])) throw new InvalidOperationException("edge " + i);
            var tf = new List<double>();
            var tb = new List<double>();
            var ti = new List<double>();
            for (int r = 0; r < 41; r++)
            {
                fast.Clear();
                long s = Stopwatch.GetTimestamp();
                PyEdges.Translate(events, count, links, bodies, fast);
                tf.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
                slow.Clear();
                s = Stopwatch.GetTimestamp();
                Baseline(events, count, links, bodies, slow);
                tb.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
                indexed.Clear();
                s = Stopwatch.GetTimestamp();
                PyEdges.Translate(events, index, changes, links, bodies, indexed);
                ti.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
            }
            double f = Median(tf), b0 = Median(tb), x = Median(ti);
            Console.WriteLine($"translate {count:N0} sorted events ({changes:N0} enter or leave) over {bodies:N0} bodies -> {fast.Count:N0} edges: scan {f:F3} ms ({f * 1e6 / count:F2} ns/event), indexed {x:F3} ms ({x * 1e6 / Math.Max(changes, 1):F2} ns/change), baseline {b0:F3} ms");
            NativeMemory.AlignedFree(index);
            NativeMemory.AlignedFree(events);
            NativeMemory.AlignedFree(links);
        }

        static void Baseline(ContactEvent* events, int count, PyLink* links, int linkCount, List<Edge> edges)
        {
            for (int i = 0; i < count; i++)
            {
                ref ContactEvent e = ref events[i];
                if (e.Kind == ContactKind.Stay) continue;
                if ((uint)e.BodyA >= (uint)linkCount || (uint)e.BodyB >= (uint)linkCount) continue;
                PyLink a = links[e.BodyA];
                PyLink b = links[e.BodyB];
                EdgeKind kind = e.IsTrigger != 0
                    ? e.Kind == ContactKind.Enter ? EdgeKind.TriggerEnter : EdgeKind.TriggerLeave
                    : e.Kind == ContactKind.Enter ? EdgeKind.ContactEnter : EdgeKind.ContactLeave;
                if (a.Slot != BondIds.NoSlot && b.Tag != PyLink.NoTag) edges.Add(new Edge(kind, b.Tag, a.Slot, b.Slot));
                if (b.Slot != BondIds.NoSlot && a.Tag != PyLink.NoTag) edges.Add(new Edge(kind, a.Tag, b.Slot, a.Slot));
            }
        }

        static PyBridgeState Field(int crates, int pads)
        {
            var state = PyBridgeState.WithOwnWorld(crates + pads + 4, slots: crates, maxAnchors: 4, snapshotWindow: 8);
            PyWorld* w = state.World;
            int side = (int)Math.Sqrt(crates) + 1;
            int ground = w->AddStatic(w->Shapes.AddBox(default, new V3(side * 0.75f + 2f, 0.5f, side * 0.75f + 2f), Q.Identity), new Pose(Q.Identity, new V3(side * 0.75f, -0.5f, side * 0.75f)), Filter.Default);
            state.SetTouch(ground, 1);
            int padShape = w->Shapes.AddBox(default, new V3(side * 0.05f, 1f, side * 0.05f), Q.Identity);
            for (int p = 0; p < pads; p++)
            {
                int pad = w->AddStatic(padShape, new Pose(Q.Identity, new V3((float)(Next() % (ulong)side) * 1.5f, 1f, (float)(Next() % (ulong)side) * 1.5f)), Filter.Default);
                state.AddTrigger(pad, (ushort)(10 + p));
            }
            int box = w->Shapes.AddBox(default, new V3(0.4f), Q.Identity);
            for (int i = 0; i < crates; i++)
                state.BindSlot((uint)i, w->AddDynamic(box, new Pose(Q.Identity, new V3((i % side) * 1.5f, 0.4f, (i / side) * 1.5f)), 1f, Filter.Default));
            return state;
        }

        static void Step(int crates, int pads)
        {
            using var a = Field(crates, pads);
            using var b = Field(crates, pads);
            var edges = new List<Edge>(crates * 4);
            const float dt = 1f / 60f;
            b.World->FixedDelta = dt;
            for (int i = 0; i < 30; i++) { edges.Clear(); a.Step(dt, edges); b.World->Step(); }
            var bridge = new List<double>();
            var raw = new List<double>();
            var translate = new List<double>();
            var scan = new List<double>();
            var scanned = new List<Edge>(crates * 4);
            int events = 0, produced = 0, changes = 0;
            for (int r = 0; r < 41; r++)
            {
                edges.Clear();
                long s = Stopwatch.GetTimestamp();
                a.Step(dt, edges);
                bridge.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
                produced = edges.Count;
                events = a.World->Events.Length;

                s = Stopwatch.GetTimestamp();
                b.World->Step();
                raw.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);

                edges.Clear();
                a.DrivesWorld = false;
                s = Stopwatch.GetTimestamp();
                a.Step(dt, edges);
                translate.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
                a.DrivesWorld = true;
                changes = a.World->Transitions.Length;

                scanned.Clear();
                s = Stopwatch.GetTimestamp();
                PyEdges.Translate(a.World->Events.Ptr, a.World->Events.Length, a.LinkTable, a.LinkCount, scanned);
                scan.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
                if (scanned.Count != edges.Count) throw new InvalidOperationException("scan");
            }
            Console.WriteLine($"step {crates:N0} bound crates on a touch ground, {pads} trigger pads: bridge {Median(bridge):F3} ms, raw py step {Median(raw):F3} ms, translate {Median(translate) * 1000:F2} us over {changes:N0} changes of {events:N0} events (scan of every event {Median(scan) * 1000:F1} us) -> {produced:N0} edges");
        }

        static void Snapshot(int crates)
        {
            using var state = Field(crates, 4);
            var edges = new List<Edge>(crates * 4);
            for (int i = 0; i < 5; i++) { edges.Clear(); state.Step(1f / 60f, edges); }
            PyWorld* w = state.World;
            long bytes = w->SnapshotSize;
            var cap = new List<double>();
            var res = new List<double>();
            for (int r = 0; r < 41; r++)
            {
                uint f = (uint)(r & 7);
                long s = Stopwatch.GetTimestamp();
                state.CaptureSnapshot(f);
                cap.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
                s = Stopwatch.GetTimestamp();
                state.RestoreSnapshot(f);
                res.Add(Stopwatch.GetElapsedTime(s).TotalMilliseconds);
            }
            double c = Median(cap), x = Median(res);
            Console.WriteLine($"snapshot {w->Bodies.Length:N0} bodies ({bytes / 1024:N0} KiB, Body {sizeof(Body)} B, Motion {sizeof(Motion)} B, warm {w->WarmContacts.Length:N0}, touching {w->Touching.Length:N0}): capture {c * 1000:F1} us ({bytes / (c * 1e6):F1} GB/s), restore {x * 1000:F1} us");
        }
    }
}
