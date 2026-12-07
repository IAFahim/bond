using System.Diagnostics;
using Bond;
using Bond.Author;
using Bond.Gen;
using Bond.Integration.Tests;
using Sv.Bond;
using Sv.Host;
using HostOptions = Sv.Host.HostOptions;
using Sv.Kernels.Lego;

var (plan, pack) = TestArenaHelper.LoadLegoPack();
using var live = LiveTables.Build(plan, BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson()));
foreach (int edges in new[] { 1, 16, 64, 0, -1 })
    Forward(edges);
Replay(16, false);
Replay(16, true);

void Forward(int edges)
{
    var bond = BondLoop.Create(Config(), live.Tables);
    try
    {
        using var loop = NewLoop();
        using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop, maxEdges: 256, maxRemoteOps: 64);
        uint hero = (uint)loop.Spawn(0);
        for (int i = 0; i < 4096; i++)
            Tick(driver, hero, At(edges, bond.NextFrame));
        string name = edges == 0 ? "forward-mixed" : edges < 0 ? "forward-idle" : $"forward-{edges}";
        const int n = 16384;
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < n; i++)
            Tick(driver, hero, At(edges, bond.NextFrame));
        Report(name, n, start, bytes, driver, loop);
    }
    finally { bond.Dispose(); }
}

void Replay(int edges, bool pending)
{
    var bond = BondLoop.Create(Config(), live.Tables);
    try
    {
        using var loop = NewLoop();
        using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop, maxEdges: 256, maxRemoteOps: 64);
        uint hero = (uint)loop.Spawn(0);
        for (int i = 0; i < 1024; i++)
            Tick(driver, hero, edges);
        for (int i = 0; i < 64; i++)
            Correction(driver, hero, edges, pending);
        const int n = 512;
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < n; i++)
            Correction(driver, hero, edges, pending);
        Report(pending ? "replay-pending-16" : "replay-16", n, start, bytes, driver, loop);
    }
    finally { bond.Dispose(); }
}

static void Correction(BondDriver<HostKernels, NoHostOpHandler> driver, uint hero, int edges, bool pending)
{
    if (pending) driver.InjectInput(42, hero);
    uint resume = driver.Bond.NextFrame;
    if (!driver.RewindAndReplay(resume - 32, resume, out uint at) || at != resume - 32)
        throw new InvalidOperationException("rewind failed: " + driver.RefusedBy);
    Tick(driver, hero, edges);
    for (int i = 1; i < 8; i++)
        Tick(driver, hero, edges);
}

static void Tick(BondDriver<HostKernels, NoHostOpHandler> driver, uint hero, int edges)
{
    for (int e = edges - 1; e >= 0; e--)
        driver.InjectInput((ushort)e, hero);
    driver.Tick();
    if (driver.LastApply != FrameResult.Ok || driver.LastObserve != FrameResult.Ok)
        throw new InvalidOperationException("tick failed");
}

static int At(int kind, uint frame) => kind != 0 ? Math.Max(0, kind) : (frame & 7) switch
{
    0 or 4 => 0,
    1 or 2 or 3 => 1,
    5 => 7,
    6 => 16,
    _ => 64,
};

static BondConfig Config()
{
    BondConfig config = BondConfig.Default;
    config.KeepBack = 96;
    return config;
}

FrameLoop<HostKernels> NewLoop() => new(pack, new HostOptions
{
    EntityCapacity = 64,
    FramesPerEpoch = 8,
    Workers = 1,
});

static void Report(string name, int n, long start, long bytes, BondDriver<HostKernels, NoHostOpHandler> driver, FrameLoop<HostKernels> loop)
{
    long elapsed = Stopwatch.GetTimestamp() - start;
    long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
    Console.WriteLine($"{name,-18} {elapsed * 1e6 / Stopwatch.Frequency / n,8:F3} us/sample {allocated/(double)n,9:F3} B/sample ({allocated} B total)  kept={driver.InputFramesKept} bond={driver.Bond.StateHash():X16} sv={loop.LastDigest:X16}");
}
