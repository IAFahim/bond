# Bond rollback and expiry benchmarks

The animation bridge previously reserved and copied all possible entities and clip slots for each rollback image. It now snapshots only the interval of entity rows ever exposed as mutable. This includes inactive slots in those rows: callers may keep a span or count reference and write through it after rewinding. Earlier snapshots restore previously unexposed rows to their zero state. Two widely separated touched entities still span the gap; a dense scene still requires a dense image. The first capture of a growing range may allocate; a warmed ring of stable extent does not.

For synchronized grant expiry, the ledger selects the same entries in wheel order before sorting by unsigned grant ID. Already monotone IDs are handled in linear time; arbitrary order uses insertion sort on small buffers and an in-place heap sort above 16. This replaces quadratic moves on expiry bursts without changing which grants are returned with a short output buffer.

## Reproduction

Use .NET 10, with the standard `sa-motion` checkout alongside `bond`:

```sh
dotnet run -c Release --project tools/Bond.Perf
```

To compare revisions, copy the identical `tools/Bond.Perf` directory to a clean worktree at `c484901`. Pass `-p:SaRoot=/absolute/path/to/sa-motion` to select the same SA checkout for both builds. The standalone harness compiles the real bridge sources and references Bond.Core and SA.Animation. No Unity Editor or model weights are needed. For timing, build first, then execute the resulting Release DLL in each tree.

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
