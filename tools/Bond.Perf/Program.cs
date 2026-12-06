using System.Diagnostics;
using Bond;
using SA.Animation;
using Sv.Bond;

static class Program
{
    static double Ns(long ticks, int n) => ticks * (1e9 / Stopwatch.Frequency) / n;

    static void Main()
    {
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
