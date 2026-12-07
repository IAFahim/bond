using System.Diagnostics;
using System.Runtime.InteropServices;
using Bond;
using SA.Animation;
using Sv.Bond;

static partial class Program
{
    static double Ns(long ticks, int n) => ticks * (1e9 / Stopwatch.Frequency) / n;

    [DllImport("libc", EntryPoint = "clock_gettime")]
    static extern int ClockGetTime(int clock, out Timespec stamp);

    [StructLayout(LayoutKind.Sequential)]
    struct Timespec { public nint Seconds, Nanoseconds; }

    static long LinuxThreadCpuNanoseconds()
    {
        const int ClockThreadCpuTimeId = 3;
        if (ClockGetTime(ClockThreadCpuTimeId, out var stamp) != 0)
            throw new InvalidOperationException("thread CPU clock unavailable");
        return (long)stamp.Seconds * 1_000_000_000L + stamp.Nanoseconds;
    }

    static void Main(string[] args)
    {
        if (args is ["--catalog-control"])
        {
            CatalogControl(4, 4096, false);
            CatalogControl(512, 4096, true);
            CatalogControl(4096, 4096, true);
            CatalogControl(4096, 64, true);
            return;
        }
        if (args is ["--snapshot-control"])
        {
            SnapshotControl(dense: true, window: 64);
            SnapshotControl(dense: true, window: 8);
            SnapshotControl(dense: false, window: 64);
            return;
        }
        if (args is ["--dense-replay-control"])
        {
            DenseReplayControl();
            return;
        }
        Snapshots(512, 32, true, false);
        Snapshots(4096, 64, false, true);
        Snapshots(4096, 64, true, true);
        SparseReplay();
        Expiry(16, false, false);
        Expiry(4096, false, true);
        Expiry(4096, true, true);
    }

    static void Snapshots(int entities, int window, bool dense, bool print)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var bridge = new SaBridgeState(new[] { 2f }, entities, 8, window);
        var clip = ClipIndex.At(0, 1);
        for (int e = dense ? 0 : entities - 1; e < entities; e++)
            Playback.Play(bridge.StatesOf(e), ref bridge.CountRef(e), clip, PlayOptions.Default);
        for (uint frame = 0; frame < window; frame++)
        {
            bridge.CaptureSnapshot(frame);
            bridge.Step(1f / 60f, null);
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        int repeats = dense ? 256 : 2048;
        long warm = GC.GetAllocatedBytesForCurrentThread();
        long t = Stopwatch.GetTimestamp();
        for (int i = 0; i < repeats; i++) bridge.CaptureSnapshot((uint)(window + i % window));
        long capture = Stopwatch.GetTimestamp() - t;
        t = Stopwatch.GetTimestamp();
        for (int i = 0; i < repeats; i++)
            if (!bridge.RestoreSnapshot((uint)(window + i % window))) throw new InvalidOperationException();
        long restore = Stopwatch.GetTimestamp() - t;
        warm = GC.GetAllocatedBytesForCurrentThread() - warm;
        if (bridge.CountOf(entities - 1) != 1 || bridge.NormalizedTime(entities - 1, 0) <= 0 || warm != 0)
            throw new InvalidOperationException("snapshot parity/allocation failure");
        if (print) Console.WriteLine(FormattableString.Invariant($"snapshot entities={entities} touched={(dense ? entities : 1)} ring={window} setup_fill_bytes={allocated} capture_ns={Ns(capture, repeats):F1} restore_ns={Ns(restore, repeats):F1} warm_bytes={warm} phase={bridge.NormalizedTime(entities - 1, 0):R}"));
    }

    static void SnapshotControl(bool dense, int window)
    {
        const int entities = 4096, blocks = 5;
        int iterations = dense ? 1024 : 8192;
        int first = dense ? 0 : entities - 1;
        var durations = new[] { 2f, 3f, 4f };
        var bridge = new SaBridgeState(durations, entities, 8, window);
        for (int e = first; e < entities; e++)
            Playback.Play(bridge.StatesOf(e), ref bridge.CountRef(e), ClipIndex.At(e % 3, 3), PlayOptions.Default);
        Span<ClipState> last = bridge.StatesOf(entities - 1);
        Span<float> expected = stackalloc float[window];
        for (uint frame = 0; frame < window; frame++)
        {
            bridge.Step(1f / 60f, null);
            bridge.CaptureSnapshot(frame);
        }

        bool cpuClock = OperatingSystem.IsLinux() && Environment.Is64BitProcess;
        long CpuStamp() => cpuClock ? LinuxThreadCpuNanoseconds() : 0;
        for (int block = -1; block < blocks; block++)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long cpuStart = CpuStamp(), wallStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++)
            {
                int slot = i % window;
                last[0].Phase = expected[slot] = 0.125f + (slot + block + 1) / 128f;
                bridge.CaptureSnapshot((uint)slot);
            }
            double captureWall = Ns(Stopwatch.GetTimestamp() - wallStart, iterations);
            double captureCpu = cpuClock ? (CpuStamp() - cpuStart) / (double)iterations : double.NaN;
            cpuStart = CpuStamp(); wallStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++)
                if (!bridge.RestoreSnapshot((uint)(i * 17 % window))) throw new InvalidOperationException("snapshot missing");
            double restoreWall = Ns(Stopwatch.GetTimestamp() - wallStart, iterations);
            double restoreCpu = cpuClock ? (CpuStamp() - cpuStart) / (double)iterations : double.NaN;
            long warm = GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (last[0].Phase != expected[(iterations - 1) * 17 % window] || bridge.CountOf(first) != 1 || (block >= 0 && warm != 0))
                throw new InvalidOperationException("snapshot parity/allocation failure");
            if (block >= 0)
                Console.WriteLine(FormattableString.Invariant($"control active={entities - first} window={window} block={block} capture_wall_ns={captureWall:F1} capture_cpu_ns={captureCpu:F1} restore_wall_ns={restoreWall:F1} restore_cpu_ns={restoreCpu:F1} warm_bytes={warm}"));
        }
    }

    static void DenseReplayControl()
    {
        const int entities = 4096, window = 64, depth = 30, samples = 15;
        const uint rewind = 39, end = rewind + depth;
        static SaBridgeState NewBridge()
        {
            var bridge = new SaBridgeState(new[] { 2f, 3f }, entities, snapshotWindow: window);
            for (int row = 0; row < entities; row++)
                Playback.Play(bridge.StatesOf(row), ref bridge.CountRef(row), ClipIndex.At(0, 2), PlayOptions.Default);
            return bridge;
        }
        static void Frame(SaBridgeState bridge, uint frame, bool corrected, List<Edge> edges)
        {
            bridge.CaptureSnapshot(frame);
            if (corrected && frame == rewind + 5)
            {
                for (int row = 0; row < entities; row += 65)
                    Playback.Play(bridge.StatesOf(row), ref bridge.CountRef(row), ClipIndex.At(1, 2), PlayOptions.Default);
            }
            bridge.Step(1f / 60f, edges);
        }
        var prediction = NewBridge();
        var authoritative = NewBridge();
        var expected = new List<Edge>(256);
        var replayed = new List<Edge>(256);
        for (uint frame = 0; frame < end; frame++)
        {
            Frame(prediction, frame, false, null);
            Frame(authoritative, frame, true, frame < rewind ? null : expected);
        }
        if (expected.Count == 0 || prediction.IsPlaying(0, 1) || !authoritative.IsPlaying(0, 1))
            throw new InvalidOperationException("correction did not affect the timeline");
        bool cpuClock = OperatingSystem.IsLinux() && Environment.Is64BitProcess;
        var wall = new double[samples];
        var cpu = new double[samples];
        for (int i = -1; i < samples; i++)
        {
            replayed.Clear();
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long cpuStart = cpuClock ? LinuxThreadCpuNanoseconds() : 0;
            long wallStart = Stopwatch.GetTimestamp();
            if (!prediction.RestoreSnapshot(rewind)) throw new InvalidOperationException("rewind missed");
            for (uint frame = rewind; frame < end; frame++) Frame(prediction, frame, true, replayed);
            double elapsed = Ns(Stopwatch.GetTimestamp() - wallStart, 1);
            double cpuElapsed = cpuClock ? LinuxThreadCpuNanoseconds() - cpuStart : double.NaN;
            if (i >= 0 && GC.GetAllocatedBytesForCurrentThread() != allocated)
                throw new InvalidOperationException("warm replay allocated");
            if (!replayed.SequenceEqual(expected)) throw new InvalidOperationException("replay edges diverged");
            for (int row = 0; row < entities; row++)
            {
                if (prediction.CountOf(row) != authoritative.CountOf(row) ||
                    prediction.IsPlaying(row, 1) != authoritative.IsPlaying(row, 1))
                    throw new InvalidOperationException("replay counts or clips diverged");
                ushort clip = (ushort)(row % 65 == 0 ? 1 : 0);
                if (prediction.NormalizedTime(row, clip) != authoritative.NormalizedTime(row, clip))
                    throw new InvalidOperationException("replay phase diverged");
            }
            if (i >= 0) { wall[i] = elapsed; cpu[i] = cpuElapsed; }
        }
        Array.Sort(wall);
        Array.Sort(cpu);
        Console.WriteLine(FormattableString.Invariant($"dense_replay active={entities} window={window} depth={depth} samples={samples} replay_wall_ns={wall[samples / 2]:F1} replay_cpu_ns={cpu[samples / 2]:F1} warm_bytes=0 edges={expected.Count}"));
    }

    static void SparseReplay()
    {
        const int entities = 1024, row = entities - 1, window = 256, depth = 30, samples = 31;
        static SaBridgeState NewBridge()
        {
            var result = new SaBridgeState(new[] { 2f }, entities);
            Playback.Play(result.StatesOf(row), ref result.CountRef(row), ClipIndex.At(0, 1), PlayOptions.Default);
            return result;
        }
        static void Frame(SaBridgeState state, uint f, bool corrected, List<Edge> edges)
        {
            state.CaptureSnapshot(f);
            if (corrected && f == window - depth + 7) state.StatesOf(row)[0].Speed = 0.25f;
            state.Step(1f / 60f, edges);
        }

        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var predicted = NewBridge();
        for (uint f = 0; f < window; f++) Frame(predicted, f, false, null);
        long setup = GC.GetAllocatedBytesForCurrentThread() - before;
        var authoritative = NewBridge();
        var expected = new List<Edge>(4);
        for (uint f = 0; f < window; f++) Frame(authoritative, f, true, f < window - depth ? null : expected);
        float phase = authoritative.NormalizedTime(row, 0);
        if (phase == predicted.NormalizedTime(row, 0)) throw new InvalidOperationException("late input did not matter");
        var seen = new List<Edge>(4);
        var times = new long[samples];
        for (int sample = -3; sample < samples; sample++)
        {
            seen.Clear();
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long t = Stopwatch.GetTimestamp();
            if (!predicted.RestoreSnapshot(window - depth)) throw new InvalidOperationException("rewind missed");
            for (uint f = window - depth; f < window; f++) Frame(predicted, f, true, seen);
            long duration = Stopwatch.GetTimestamp() - t;
            if (GC.GetAllocatedBytesForCurrentThread() != allocated) throw new InvalidOperationException("replay allocated");
            if (phase != predicted.NormalizedTime(row, 0) || !seen.SequenceEqual(expected))
                throw new InvalidOperationException("replay diverged");
            if (sample >= 0) times[sample] = duration;
        }
        Array.Sort(times);
        Console.WriteLine(FormattableString.Invariant($"replay entities={entities} touched=1 ring={window} depth={depth} setup_fill_bytes={setup} replay_ns={Ns(times[samples / 2], 1):F1} warm_bytes=0 phase={phase:R}"));
    }

    static unsafe void Expiry(int n, bool shuffled, bool print)
    {
        uint[] ids = Enumerable.Range(1, n).Select(v => (uint)v).ToArray();
        if (shuffled) new Random(531).Shuffle(ids.AsSpan());
        var ledger = Ledger.Create(n, 32);
        try
        {
            foreach (uint id in ids)
            {
                var grant = new Grant { Id = id, Expire = 20 };
                if (!ledger.Open(ref grant, out _)) throw new InvalidOperationException();
            }
            var result = new int[n];
            fixed (int* output = result)
            {
                ledger.Due(20, output, n);
                int repeats = 32;
                long warm = GC.GetAllocatedBytesForCurrentThread(), t = Stopwatch.GetTimestamp();
                for (int i = 0; i < repeats; i++)
                    if (ledger.Due(20, output, n) != n) throw new InvalidOperationException();
                long elapsed = Stopwatch.GetTimestamp() - t;
                warm = GC.GetAllocatedBytesForCurrentThread() - warm;
                for (int i = 0; i < n; i++)
                    if (ledger.At(output[i])->Id != (uint)(i + 1)) throw new InvalidOperationException("expiry order");
                if (warm != 0) throw new InvalidOperationException("expiry allocated");
                if (print) Console.WriteLine(FormattableString.Invariant($"expiry grants={n} order={(shuffled ? "shuffled" : "increasing")} due_ns={Ns(elapsed, repeats):F1} warm_bytes={warm}"));
            }
        }
        finally { ledger.Dispose(); }
    }
}
