using System;
using System.Diagnostics;
using Bond;
using Bond.Gen;
using Sv;
using Sv.Bond;
using Sv.Host;
using Sv.Kernels.Lego;
using Xunit;
using SvHostOptions = Sv.Host.HostOptions;

namespace Bond.Integration.Tests
{
    [Collection(AllocationCollection.Name)]
    public unsafe class ScaleZeroAllocTests
    {
        [Fact]
        public void OneMillionEntityMaskedOpAndHundredThousandEdgeObserveAllocateZeroBytesWarm()
        {
            const int OneMillionEntities = 1_000_000;
            const int ChunkCount = (OneMillionEntities + 63) / 64; // 15,625 chunks
            const int EdgeCount = 100_000;

            var (plan, pack) = TestArenaHelper.LoadLegoPack();
            BondPackConfig cfg = BondPackConfig.Parse(TestArenaHelper.BuildLegoSpeakJson());
            using var live = global::Bond.Gen.LiveTables.Build(plan, cfg);

            BondConfig bondCfg = BondConfig.Default;
            bondCfg.Window = 64;
            bondCfg.KeepBack = 16;
            bondCfg.ChunkCount = ChunkCount;
            bondCfg.Masks = 16;
            bondCfg.MaxOpsPerFrame = OneMillionEntities + 4096;

            var bond = BondLoop.Create(bondCfg, live.Tables);
            Edge* edges = (Edge*)Mem.Alloc((long)EdgeCount * sizeof(Edge));
            try
            {
                using var loop = new FrameLoop<HostKernels>(pack, new SvHostOptions
                {
                    EntityCapacity = OneMillionEntities,
                    Policy = StoragePolicy.Shared,
                    Workers = 1,
                    EventCapacity = 16384,
                });

                // Spawn 1,024 live entities across shared chunks
                for (int i = 0; i < 1024; i++)
                    loop.Spawn(0);

                // Allocate a 1M-entity mask (15,625 words) with 1,024 targets set
                ushort maskId = bond.Masks.Acquire();
                Assert.NotEqual(BondIds.NoMask, maskId);
                ulong* maskWords = bond.Masks.Words(maskId);
                for (uint s = 0; s < 1024; s++)
                    ChunkMask.Set(maskWords, s);

                // Populate 100,000 sorted non-matching edges for fast Observe benchmark
                for (int i = 0; i < EdgeCount; i++)
                    edges[i] = new Edge(EdgeKind.Input, 99, (uint)i);

                ushort hitVerb = (ushort)live.VerbIndex("hit");
                live.Tables.Verbs[hitVerb].MaxTargets = OneMillionEntities;
                var ctx = BondContext.Empty(0);
                ctx.SetMask = maskId;

                var sink = new SvBondSink<HostKernels, NoHostOpHandler>(loop, default);
                var reader = new SvStateReader<HostKernels>(loop);

                // Warmup pass past one full SV journal ring (64+ frames) so all buffers, epochs, and JIT are steady-state
                for (uint w = 0; w < 70; w++)
                {
                    ctx.SubmitFrame = w;
                    var warmCmd = new BondCommand { Verb = hitVerb, Who = Who.Set, Presence = Has.Amount, Amount = 1 };
                    Assert.Equal(Verdict.Accepted, bond.Admit(ref warmCmd, ref ctx, 0, 10000, w).Verdict);
                    Assert.Equal(FrameResult.Ok, bond.Apply(w, ref sink));
                    loop.Step();
                    Assert.Equal(FrameResult.Ok, bond.Observe(w, edges, EdgeCount, ref reader));
                }

                // Measure warm frames: 0 B managed allocation
                long dAdmit = 0, dApply = 0, dStep = 0, dObserve = 0;
                var sw = Stopwatch.StartNew();
                for (uint f = 70; f < 75; f++)
                {
                    ctx.SubmitFrame = f;
                    var cmd = new BondCommand { Verb = hitVerb, Who = Who.Set, Presence = Has.Amount, Amount = 1 };
                    long t0 = GC.GetAllocatedBytesForCurrentThread();
                    var res = bond.Admit(ref cmd, ref ctx, 0, 10000, f);
                    long t1 = GC.GetAllocatedBytesForCurrentThread();
                    var app = bond.Apply(f, ref sink);
                    long t2 = GC.GetAllocatedBytesForCurrentThread();
                    loop.Step();
                    long t3 = GC.GetAllocatedBytesForCurrentThread();
                    var obs = bond.Observe(f, edges, EdgeCount, ref reader);
                    long t4 = GC.GetAllocatedBytesForCurrentThread();
                    dAdmit += t1 - t0;
                    dApply += t2 - t1;
                    dStep += t3 - t2;
                    dObserve += t4 - t3;
                    if (res.Verdict != Verdict.Accepted || app != FrameResult.Ok || obs != FrameResult.Ok)
                        throw new InvalidOperationException($"Unexpected status at f={f}: {res.Verdict}/{app}/{obs}");
                }
                sw.Stop();
                long totalAlloc = dAdmit + dApply + dStep + dObserve;
                Assert.True(totalAlloc == 0L, $"Expected 0 B warm alloc, got total={totalAlloc} (Admit={dAdmit}, Apply={dApply}, Step={dStep}, Observe={dObserve})");
                Assert.True(sw.ElapsedMilliseconds < 2000, $"Expected 5 warm 1M-mask + 100k-edge frames < 2000ms, got {sw.ElapsedMilliseconds}ms.");
            }
            finally
            {
                Mem.Free(edges);
                bond.Dispose();
            }
        }
    }
}
