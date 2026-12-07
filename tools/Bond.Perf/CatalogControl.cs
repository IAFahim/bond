using System.Diagnostics;
using System.Runtime.InteropServices;
using Bond;
using SA.Animation;
using Sv.Bond;

static partial class Program
{
    static void CatalogControl(int clips, int active, bool mixed)
    {
        const int entities = 4096, window = 64, depth = 30, samples = 11;
        const uint rewind = 39, end = rewind + depth;
        int first = entities - active;
        var durations = new float[clips];
        for (int i = 0; i < clips; ++i) durations[i] = 2f + (i % 8) / 4f;
        int NormalClip(int e) => (e * 107 + clips / 2) % clips;
        int CorrectedClip(int e) => (NormalClip(e) + clips / 2 + 1) % clips;
        SaBridgeState NewBridge()
        {
            var bridge = new SaBridgeState(durations, entities, snapshotWindow: window);
            for (int e = first; e < entities; ++e)
            {
                var row = bridge.StatesOf(e);
                ref int count = ref bridge.CountRef(e);
                Playback.Play(row, ref count, ClipIndex.At(NormalClip(e), clips), PlayOptions.Default.WithSpeed(0.5f + (e % 7) / 8f));
                if (mixed && e % 5 == 0)
                    Playback.Play(row, ref count, ClipIndex.At((e % 2 == 0 ? NormalClip(e) : e + 9) % clips, clips), PlayOptions.Default.WithLayer(1));
            }
            return bridge;
        }
        void Apply(SaBridgeState bridge, uint frame, bool corrected)
        {
            if (!corrected || frame != rewind + 5) return;
            var host = new SaMotionBridge(bridge);
            for (int e = first; e < entities; e += 65)
            {
                var op = new BondOp { Kind = (OpKind)BondPorts.SaTransition, A = (ushort)CorrectedClip(e), Amount = 200 };
                host.Handle(ref op, (uint)e);
            }
        }
        void Frame(SaBridgeState bridge, uint frame, bool corrected, List<Edge> edges)
        {
            bridge.CaptureSnapshot(frame);
            Apply(bridge, frame, corrected);
            bridge.Step(1f / 60f, edges);
        }
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var predicted = NewBridge();
        for (uint frame = 0; frame < end; ++frame) Frame(predicted, frame, false, null);
        long setup = GC.GetAllocatedBytesForCurrentThread() - before;
        var authoritative = NewBridge();
        var expected = new List<Edge>(active * 4);
        var actual = new List<Edge>(active * 4);
        for (uint frame = 0; frame < end; ++frame)
        {
            Apply(authoritative, frame, true);
            authoritative.Step(1f / 60f, frame < rewind ? null : expected);
        }
        if (predicted.IsPlaying(first, (ushort)CorrectedClip(first)) || !authoritative.IsPlaying(first, (ushort)CorrectedClip(first)) || expected.Count == 0)
            throw new InvalidOperationException("correction had no effect");
        bool hasCpuClock = OperatingSystem.IsLinux() && Environment.Is64BitProcess;
        long CpuStamp() => hasCpuClock ? LinuxThreadCpuNanoseconds() : Stopwatch.GetTimestamp();
        var wall = new long[samples];
        var cpu = new long[samples];
        var capture = new long[samples];
        var step = new long[samples];
        ulong hash = 14695981039346656037ul;
        for (int i = -2; i < samples; ++i)
        {
            actual.Clear();
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long start = CpuStamp(), wallStart = Stopwatch.GetTimestamp(), snapTicks = 0, stepTicks = 0;
            if (!predicted.RestoreSnapshot(rewind)) throw new InvalidOperationException("missing snapshot");
            for (uint frame = rewind; frame < end; ++frame)
            {
                long timer = CpuStamp();
                predicted.CaptureSnapshot(frame);
                snapTicks += CpuStamp() - timer;
                Apply(predicted, frame, true);
                timer = CpuStamp();
                predicted.Step(1f / 60f, actual);
                stepTicks += CpuStamp() - timer;
            }
            long elapsed = CpuStamp() - start, wallTicks = Stopwatch.GetTimestamp() - wallStart;
            if (i >= 0 && GC.GetAllocatedBytesForCurrentThread() != allocated) throw new InvalidOperationException("warm replay allocated");
            if (!actual.SequenceEqual(expected)) throw new InvalidOperationException("edge sequence diverged");
            for (int e = first; e < entities; ++e)
            {
                var observed = MemoryMarshal.AsBytes(predicted.StatesOf(e));
                if (predicted.CountOf(e) != authoritative.CountOf(e) || !observed.SequenceEqual(MemoryMarshal.AsBytes(authoritative.StatesOf(e))))
                    throw new InvalidOperationException("state diverged");
                if (i == 0)
                {
                    foreach (byte b in observed) hash = (hash ^ b) * 1099511628211ul;
                    hash = (hash ^ (uint)predicted.CountOf(e)) * 1099511628211ul;
                }
            }
            if (i == 0)
                foreach (var edge in actual) hash = (hash ^ edge.Slot ^ ((ulong)edge.Id << 32) ^ ((ulong)edge.Kind << 48)) * 1099511628211ul;
            if (i >= 0) { wall[i] = wallTicks; cpu[i] = elapsed; capture[i] = snapTicks; step[i] = stepTicks; }
        }
        Array.Sort(wall); Array.Sort(cpu); Array.Sort(capture); Array.Sort(step);
        double CpuNs(long ticks) => hasCpuClock ? ticks : Ns(ticks, 1);
        int mid = samples / 2;
        Console.WriteLine(FormattableString.Invariant($"catalog clips={clips} active={active} mixed={mixed} wall_ns={Ns(wall[mid], 1):F1} cpu_ns={CpuNs(cpu[mid]):F1} capture_ns={CpuNs(capture[mid]):F1} step_ns={CpuNs(step[mid]):F1} setup_bytes={setup} warm_bytes=0 edges={expected.Count} state_edges_hash={hash:X16}"));
    }
}
