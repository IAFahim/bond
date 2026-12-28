# Bond rollback and expiry benchmarks

The animation bridge previously reserved and copied all possible entities and clip slots for each rollback image. It now snapshots only the interval of entity rows ever exposed as mutable. This includes inactive slots in those rows: callers may keep a span or count reference and write through it after rewinding. Earlier snapshots restore previously unexposed rows to their zero state. Two widely separated touched entities still span the gap; a dense scene still requires a dense image. The first capture of a growing range may allocate; a warmed ring of stable extent does not.

For synchronized grant expiry, the ledger selects the same entries in wheel order before sorting by unsigned grant ID. Already monotone IDs are handled in linear time; arbitrary order uses insertion sort on small buffers and an in-place heap sort above 16. This replaces quadratic moves on expiry bursts without changing which grants are returned with a short output buffer.

## Reproduction

Use .NET 10, with the standard `sa` checkout alongside `bond`:

```sh
dotnet run -c Release --project tools/Bond.Perf
```

To compare revisions, copy `eng/sa.props` and the identical `tools/Bond.Perf` directory to a clean worktree at `c484901`. Pass `-p:SaRoot=/absolute/path/to/sa` to select the same SA checkout for both builds. The standalone harness compiles the real bridge sources and references Bond.Core and SA.Animation. No Unity Editor or model weights are needed. For timing, build first, then execute the resulting Release DLL in each tree.

## Observed on Linux x64

SDK 10.0.401, same CPU affinity and no tier transition, original/candidate/candidate/original/original/candidate. Table values are medians of three processes per version. Each replay process used 31 measured samples after warm-up. Memory is managed bytes **allocated** by construction and complete first ring fill, not process RSS.

| Workload | Original | Changed |
|---|---:|---:|
| Rewind, apply a late speed correction and replay 30 frames: 1,024 capacity, one active entity at index 1,023, default 256 snapshots | 258.804 µs | 1.753 µs |
| Construction + fill for that same bridge | 62,147,856 B | 332,024 B |
| Capture / restore only, 4,096 capacity, one active entity at index 4,095, 64 snapshots | 67.176 / 58.784 µs | 0.030 / 0.027 µs |
| Construction + fill for that 64-frame bridge | 62,841,072 B | 989,432 B |
| Dense control, 4,096 active, 64 snapshots: capture / restore | 64.495 / 54.026 µs | 71.038 / 59.813 µs |
| Dense control: construction + fill | 62,848,456 B | 62,840,056 B |
| Enumerate 4,096 grants due on one tick, opened in increasing ID order | 7.386 ms | 11.792 µs |
| Same 4,096 grants, shuffled IDs | 4.091 ms | 244.708 µs |

The sparse replay matched the on-time corrected animation phase and emitted edge sequence. All warm measurements allocated zero bytes. Dense timing was noisy and did not establish a speedup; this change targets sparse population, not universal throughput. The replay measurement is for the SA bridge, not an entire game tick or network stack.

## Dense snapshot follow-up

The old roughly 10% dense slowdown did not reproduce in an alternating control using a pinned thread's CPU clock rather than just wall time. On the same 4,096-active / 64-slot control, the original `c484901` and sparse-history delivery `c7fff8b` measured 71.39 and 73.41 µs CPU to capture, and 69.85 and 68.59 µs to restore. A 2–3% difference with this run-to-run spread does not establish a regression.

The follow-up uses typed bounded copies on all platforms. AVX-capable .NET 8+ x86/x64 additionally uses streaming stores for the clip-state copy when the snapshot covers every row, the copy is at least 512 KiB, and the full history of clip states would be at least 48 MiB. This avoids fetching cache lines just to overwrite them. Small, partial, non-AVX, and Unity captures use the portable path; all restores still use cached copies. The live arrays and snapshot contents do not change. Dense memory usage is unchanged.

Copy the follow-up harness into the comparison checkout as above. On Linux x64, pin the same CPU and alternate the two already-built DLLs with `DOTNET_TieredCompilation=0`, passing each mode separately:

```sh
DOTNET_TieredCompilation=0 taskset -c 1 dotnet tools/Bond.Perf/bin/Release/net10.0/Bond.Perf.dll --snapshot-control
DOTNET_TieredCompilation=0 taskset -c 1 dotnet tools/Bond.Perf/bin/Release/net10.0/Bond.Perf.dll --dense-replay-control
```

Observed on an AMD EPYC 9V74, .NET SDK 10.0.401, four alternating processes per version. The snapshot control reports five post-warm-up blocks per process; the replay control reports each process's median of 15 corrected replays. Values below are medians, reported as thread CPU time unless marked wall.

| Workload | `c7fff8b` | Follow-up |
|---|---:|---:|
| 4,096 active, 64 slots: capture / restore | 66.57 / 60.11 µs | 26.53 / 54.38 µs |
| 4,096 active, 8 slots: capture / restore | 24.47 / 23.47 µs | 24.54 / 23.95 µs |
| One active, 4,096 reserved, 64 slots: capture / restore | 25.1 / 31.2 ns | 18.6 / 18.8 ns |
| 4,096 active, 64 slots: rewind 30, apply corrected clips, and replay | 5.754 ms | 4.730 ms |
| Same dense replay, wall time | 9.145 ms | 7.226 ms |

The significant change here is capture (2.51× for the large dense ring); restore timings varied across repetitions. In the replay, 64 avatars switched clips on a corrected frame. Both revisions matched all 128 edges in order, each avatar's final clip/phase and count, and zero managed allocations after warm-up. The 17.8% drop in replay CPU time is for the SA bridge only, not the entire gameplay tick. The AVX result is for this machine and workload; it is not a claim about Unity, ARM, or all AVX hardware.

## Large animation catalogs

The playing-edge history used to reserve a catalog-wide bitset for each tracked row and each snapshot, even when an avatar could play only a few clips at once. Large catalogs now use a sorted, deduplicated set of active clip IDs, capped by the avatar's state capacity. A clip still emits one edge per entity, even if it is played on two layers. Both representations emit changes in entity and then clip order, and both preserve previous plays across restore. Small catalogs and rows with more than 32 state slots keep the bitset.

Build the exact same `tools/Bond.Perf` harness at both revisions and use the same SA checkout. The following measures restoration, corrected transition commands, 30 frames of recapture and playback, and edge emission:

```sh
DOTNET_TieredCompilation=0 taskset -c 1 dotnet tools/Bond.Perf/bin/Release/net10.0/Bond.Perf.dll --catalog-control
```

AMD EPYC 9V74 Linux x64, SDK 10.0.401, SA checkout `a092673`. The table reports medians of four alternating processes per revision, each with 11 measured replays and two warm-ups. CPU time is per thread. Allocation counts cover construction and the initial 64-slot history fill, not peak RSS. Each scene reserved 4,096 tracked rows with eight state slots each. The mixed scenes combined single-clip avatars with layered avatars, including duplicate clips on different layers. Every run agreed on the final state bytes and the complete ordered edge sequence against the on-time corrected run; matching state/edge hashes also cross-checked the two revisions. Every warmed replay allocated 0 B.

| Catalog and activity | `efa4006` replay CPU | Follow-up replay CPU | `efa4006` setup + fill | Follow-up setup + fill |
|---|---:|---:|---:|---:|
| 4,096 clips, 4,096 mixed active | 28.043 ms | 5.900 ms | 197,025,488 B | 64,969,952 B |
| 512 clips, 4,096 mixed active | 8.740 ms | 5.776 ms | 77,749,520 B | 64,969,952 B |
| 4,096 clips, 64 mixed active | 453.95 µs | 98.19 µs | 6,069,968 B | 2,006,240 B |
| 4 clips, 4,096 single-clip active | 5.370 ms | 4.673 ms | 62,840,024 B | 62,840,024 B |

In the large dense case, playback and edge stepping fell from 22.23 to 4.91 ms CPU, and recapturing the history frames fell from 5.11 to 1.02 ms. This is the SA bridge's part of rollback, not the whole game. The small-catalog control was noisy and does not establish a general small-catalog speedup.
