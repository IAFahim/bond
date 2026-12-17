# Bond.Bind: the binding table

Bond.Bind moves numbers from one library's columns into another's every frame, for millions of bodies, with no code per binding. It was built for py, the physics library: sv's Mass lane becomes py's inverse mass, a tl span turns a hurtbox's collision bit on and off, a Gi gradient pushes every body in a crowd. It references nothing, so the same rows join any two libraries.

## Rows

A table holds three kinds of row and runs them in this order, each kind in the order it was added:

| Row | Reads | Writes | Example |
|---|---|---|---|
| `LaneToFloatRow` | an int lane: dense, sv v4 strided (`lanes[chunk*ChunkInts + lane*64 + row]`) or a table of chunk pointers | a float column or a float field in an array of structs: `lane * Scale + Offset`, or `1 / (lane * Scale)` (0 when not above 0), clamped to `[Min, Max]` | sv `Mass` in grams to py `Motion.InvMass` |
| `FlagSelectRow` | an int lane against a threshold, a byte per body (tl `While<T>`), or a bit per body | masked bits of a uint per body (a filter or mode word, in a column or a struct), or a bit per body | tl hurtbox span to `Filter.CollidesWith`; tl flight span to `Modes.NoGravity` |
| `AddScaledRow` | up to three float sources, dense or strided | `target += source * K` per axis | Gi `SenseGradientColumn` output to force X and Z; tl `Force` to force |

Every row has its own member bits, one `ulong` per 64 bodies. An optional map sends body `i` to source slot `map[i]` (`-1` skips it), for when body and sv slot numbers differ.

`Describe()` prints the table as text, one line per row, in run order.

## Laws (each is a test)

- Every row gives the same bits as its per-body loop, with the vector path on or off, in every layout.
- Rows run in table order: a later flag row decides its own bits for its members, and adds sum in order.
- A gated lane row writes a body only when its lane value changed since this row last wrote it, and reports exactly those bodies in its dirty bits; a body that joins the row is written on its first run.
- A row whose member bits are empty writes nothing.
- Warm runs allocate nothing.

## Contract for callers

- Size every buffer the table reads or writes to `PaddedCapacity` bodies (a multiple of 64). Vector paths read whole chunks.
- After restoring a gated row's targets (rewind), call `Reprime()` so every member is written once from its lane.
- Strides are in bytes; `0` means dense. Vector paths run on dense columns; strided targets take the scalar path.
- No fused multiply-add anywhere, so the netstandard2.1, portable and net10.0 builds give the same bits.

## Numbers

`tools/Bond.Bind.Perf` checks that vector, scalar and a hand-written loop agree bit for bit, then times paired runs (taskset to one core of a Xeon 2.1 GHz with AVX2, .NET 10.0.116, 15 pairs, median). Six rows per body: inverse mass and friction (gated), hurtbox filter, enabled bit, Gi push, tl force; 1% of bodies change mass and hurtbox each frame.

| Bodies in the rows | Bond.Bind | Scalar path | Hand-written loop | Same rows, no members |
|---|---|---|---|---|
| 1M of 1M | 7.4 to 10.1 ms | 18.0 to 23.4 ms | 15.0 to 21.4 ms | 0.08 ms |
| 4M of 4M | 31.0 to 40.8 ms | 69.1 to 81.4 ms | 50.4 to 69.4 ms | 0.26 to 0.34 ms |
| 42k of 4M | 0.9 to 1.4 ms | 1.3 to 2.1 ms | 2.9 to 6.5 ms | 0.2 to 0.5 ms |

Per row at 1M, all members: inverse mass 0.6 ns, friction 0.4 ns, hurtbox filter 0.4 to 0.5 ns, enabled bit 0.2 ns, Gi push 0.6 ns, tl force (12-byte stride) 2.1 to 2.8 ns per body. Into py-shaped arrays of structs (64-byte `Body`, 88-byte `Motion`), four rows take about 28 ns per body, because each row walks a whole struct per body. Ranges are separate runs on a shared machine.

```bash
dotnet run -c Release --project tools/Bond.Bind.Perf            # 1M and 4M bodies
dotnet run -c Release --project tools/Bond.Bind.Perf 262144 9   # sizes, pairs
```
