# Bond driver input history

`BondDriver` retains local input edges until the Bond input journal can no longer rewind to their frame. Instead of allocating a managed array for each populated frame, the driver now reuses buffers after the original eviction point. It records a logical count, so neither a partly filled buffer nor an old tail turns into an extra input on replay. Re-injecting on a retained frame appends to its saved inputs. The final canonical edge sort is unchanged.

The free lists are per driver and keep at most one 64-frame eviction interval's worth of buffers per size class. Batches up to eight use exact sizes; larger batches up to 256 round up to a power of two. Larger bursts still work, but their buffers are not cached. Initial window fill and increases in input load can still allocate. This is an improvement in ongoing allocation, not a claim that the driver retains fewer bytes or uses less process memory.

Pending inputs during a rewind use the same bounded reuse scheme. Each replay call leases its own saved buffer. Inputs queued from a virtual callback during a nested replay are separate from the outer call's waiting inputs.

## Reproduction

With .NET 10 and the standard workspace layout (the Bond, SV, TL, Gi, SA Motion and Needle repos are siblings):

```sh
dotnet build -c Release tools/Bond.InputPerf
DOTNET_TieredCompilation=0 dotnet tools/Bond.InputPerf/bin/Release/net10.0/Bond.InputPerf.dll
dotnet test -c Release tests/Bond.Integration.Tests --filter FullyQualifiedName~InputHistoryTests
```

To reproduce the baseline, copy the identical `tools/Bond.InputPerf` directory to Bond revision `c7fff8b` and keep all dependency revisions fixed. The console benchmark drives the same actual SV Lego host and Bond driver on both revisions, using one spawned entity and single-threaded SV steps. Forward samples are single complete frames. Replay samples rewind and replay 32 frames, then advance 8 more loaded frames. The pending-input case queues one local input before rewinding. The benchmark does not include packet transport or rendering.

## Linux x64 results

.NET SDK 10.0.403, one pinned CPU, tiering disabled for benchmarks. Five alternating process runs per revision. Each process measured 16,384 forward frames per case or 512 replay samples per case, after warm-up. Allocations are managed bytes on the driver thread. Timings are wall-time medians; observed ranges overlap between versions, so there is no firm latency claim.

| Workload | Baseline B/sample | Final B/sample | Baseline µs/sample | Final µs/sample |
|---|---:|---:|---:|---:|
| One input each forward frame | 40 | 0 | 2.887 | 2.582 |
| 16 inputs each forward frame | 216 | 0 | 2.939 | 2.701 |
| 64 inputs each forward frame | 792 | 0 | 4.411 | 4.133 |
| Mixed batches, including empty frames | 155 | 0 | 3.656 | 2.753 |
| No input | 0 | 0 | 2.490 | 2.590 |
| 16 inputs/frame, rewind and replay | 1,728 | 0 | 156.839 | 129.606 |
| 16 inputs/frame, rewind and replay with local input waiting | 1,784 | 0 | 103.027 | 109.886 |

The history-buffer change alone reduced the last row to 40 B/sample. Leasing the pending-input buffer eliminated those final 40 bytes. Tests also cover stale-tail rejection, duplicate/canonical input ordering, reinjection into retained frames, real late wire corrections against an on-time peer, repeated rewind across journal wraps, refused rewind retaining local input, and nested replay from a virtual callback.
