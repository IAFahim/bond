# Bond v0 Normative Contract (Verified Against `sv`, `needle-cs`, `tl.unity`, `gi-unity`)

Every item below is verified directly against the upstream repositories (`sv` main, `needle-cs` master, `tl` main + `perf/662-fused-row`, `tl.unity` main + `perf/662-fused-row`, `gi-unity` main).

---

## 1. VERIFY Audit Table

### `sv` (`S1`–`S13`)

| # | Question | Verified Answer | Contract / Integration Rule |
|---|---|---|---|
| **S1** | Can a card be granted or revoked at run time as logged input? | **No.** `HostPack.Cards` / `StatMachine` card arrays are fixed at `World.Create` time. | Model dynamic card-like states with a flag (`FlagGrant`) / intrinsic counter + rule conditions (`self.Flag > 0`). |
| **S2** | Are stat ops, spawns, and kills in the input log, and replayed by `Resolve`? | **Yes.** `FrameLoop<TKernels>.Inputs(long frame)` (`sv/src/Sv.Host/Frame.cs`) replays `log.Commands` (Spawn/Kill), `log.StatOps` (`Modify`), and `log.CopyRecords` (`writer->Send`). | When **no Bond reactors are armed**, `sv.Resolve()` replays straight. When **Bond reactors are armed**, use Bond's journal/ledger + game-driven `sv.Rewind(epoch)` + re-step (`BondSession.Rewind`), **never** `sv.Resolve()` across reactor outputs. |
| **S3** | How does a record lower an intrinsic? | `StatOp` mutates stats directly (`ShapeKind.Added` / `Multi` / `Cap`, positive or negative `Amount`, `StatLayer.Core` / `External`). `Effect` / `Send` delivers `int Amount` to a `channel` (clamped/processed by generated `Kernels`). | Use paired channels (`ChInvisOn` / `ChInvisOff`, etc.) or subtracting channels for reversible flag/effect verbs; use `StatOp.Add` + `StatOp.RemoveSource` for stat grants. |
| **S4** | Can `WHEN` compare a value with another value or percent of one? | `sv`'s compiled pack supports `rules.sv.json` expressions in `Kernels.Expressions.cs`. `Bond.Core` evaluates `CondForm.ValueConst`, `CondForm.ValueRatio`, and `CondForm.Level` directly on `IStateReader.Read`/`Level`. | Bond rules use `CondForm.ValueRatio` (`A * Den op Num * B`) and `CondForm.Level` at runtime on tier 2 without needing tier-3 C# recompilation. |
| **S5** | Can host set `origin` and `depth` on records it sends (`EffectKey.Pack` has both)? | `FrameLoop.Send(...)` takes `Origin origin = Origin.Direct` (hardcodes `depth: 0`); `EffectWriter*` (`host.Sender(i)`) sends any `EffectKey.Pack(target, source, kind, channel, origin, depth)` with `depth` in `0..3` (`DepthLimit = 3`). | Bond passes `Origin` through `SvBondSink` and tracks exact `TaintDepth` (`0..MaxDepth`) independently in its derived journal + taint cache (`TaintFrames`). |
| **S6** | Is there a value shared by a whole template or whole world that rules can read? | `sv` stores immutable per-template `TemplateValues` defaults and per-entity lanes (`StoragePolicy.Shared` shares unmodified chunks). | World-wide state lives on a designated world entity slot or Bond flags; per-template rules match via `ClassKind.Template` + `World.TemplateOf((int)(slot >> 6))`. |
| **S7** | Bulk read of a lane per chunk, and `"template of this slot"`? | `Sv.Core.World.TemplateOf(int chunk)` (`sv/src/Sv.Core/World.cs:217`) takes **`chunk` (`slot >> 6`)**, NOT `slot`. Exposed on `FrameLoop<TKernels>.World`. | `SvStateReader.TemplateOf(uint slot)` calls `host.World.TemplateOf((int)(slot >> 6))`. Do **not** pass raw `slot` to `World.TemplateOf`. |
| **S8** | May jobs call `Read` and `Level` after `Step`? | **Yes.** `FrameLoop.Read` / `Level` read committed world storage safely outside `Step`. | Burst/worker jobs may read `World`; `BondLoop.Observe` runs on the main thread after `Step`. |
| **S9** | `ISvWorld` lacks `Events`, `Rewind`, `Late`, `Sender`. Are they on `SvWorld<T>`? | `ISvWorld` (`com.sv.unity.v4/Runtime/SvWorld.cs`) is minimal; `SvWorld<TKernels>.Loop` (`FrameLoop<TKernels>`) exposes `Events`, `EventCount`, `Rewind`, `Late`, `Resolve`, `Sender`, `World`. | Glue and `com.bond.unity` hold a typed `SvWorld<TKernels>` / `FrameLoop<TKernels>` reference alongside `ISvWorld`. |
| **S10** | Width and free range of `stat-op` source IDs? | **`EffectKey.SlotBits = 22`**, **`SlotMask = 0x3FFFFF`**, **`NoSource = 0x3FFFFF`** (`sv/src/Sv.Core/Effect.cs`). (`grant \| 0x80000000u` truncates to `0`!) | Reserve bit 21 (`0x200000`): `SourceId(uint grant) = (int)(0x200000u \| (grant & 0x1FFFFFu))` for grants `1..0x1FFFFE` (2,097,150 distinct Bond grants with zero collision against slots `0..0x1FFFFF` or `NoSource = 0x3FFFFF`). |
| **S11** | Does a `sv` slot have a generation the host can read? | **No.** `ChunkMeta` tracks `Template`, `Live`, `Dying` 64-bit masks and `DeathEpochOf`, not per-slot generations. | Bond keeps grant birth frames (`Grant.Born`) and handles `Kill` notifications before slot reuse. |
| **S12** | Does `PackReader` ignore extra files in the pack folder? | **Yes.** `PackEmitter.ReadFolder` (`sv/src/Sv.Rules/Emit/PackEmitter.cs`) reads only `values.sv.json`, `rules.sv.json`, `cards.sv.json`, `templates.sv.json`. | Keep `speak.bond.json` and `words.bond.json` cleanly in the same pack folder. |
| **S13** | Can `Sv.Rules` run inside a dev player? | **Yes** (`net10.0;netstandard2.1`, zero IDE deps), but C#/Burst compilation of emitted `.g.cs` requires Editor/Roslyn. | `Sv.Rules` can inspect/validate JSON in dev builds; live tier-3 C# bake is Editor-only, while Bond tier-2 rules run everywhere including shipped players. |

### `Needle` (`N1`–`N9`)

| # | Question | Verified Answer | Contract / Integration Rule |
|---|---|---|---|
| **N1** | Layout and size of generated command union; how many fit in the `1,024`-byte reply? | `EmitCommands` (`Needle.Generators/EmitCommands.cs`) emits `[StructLayout(LayoutKind.Sequential)]` structs + `Command.Kind` + `Command.Presence` + flat args (`32`–`64` B/cmd). `ChannelLimits.CallsCapacity = 1024` (`CallsUtf8`). | At `<= 64` B per command, `CallsUtf8` holds up to 16 commands per reply cleanly. |
| **N2** | Does typed path work with top-K shortlist (`RetrievalTopK`)? | **Yes.** `HostOptions.Session` forwards `NeedleOptions.RetrievalTopK` to `NeedleSession`, which builds `toolEmbeddings` when `RetrievalTopK > 0 && tools.Count > RetrievalTopK && model.HasEmbeddingHead`. | Use one compact tool family (`<= 8` tools) when `RetrievalTopK` equals tool count, or route first and shortlist when larger. |
| **N3** | Can one host serve several tool sets on one model and one thread? | `NeedleHost` binds one `ToolsJson` / `NeedleSession` (`NeedleHost.cs:82`). | One `NeedleHost` per active tool family, or share one loaded `Model` across families / use one flat router + family union. |
| **N4** | Are several calls in one reply kept in order? | **Yes.** `CallsUtf8` / `FunctionCalls` preserves emitted call order and `EmitDispatch` calls handlers sequentially. | Spoken rules emit `WHEN`, `IF`, `THEN`, `FOR/HOLD` clauses sequentially onto one `RuleDraft`. |
| **N5** | How big can an enum be before prompt exceeds `MaxPositions` (`2048`)? | `NeedleSession` checks `contextCapacity = Math.Min(options.Context, model.Geometry.MaxSeq)` (`2048`). | Keep grammar enums small (`<= 16`–`32` literals); route open unit/event/area names through `NameTable` (`Hash64.Name`). |
| **N6** | Does `needle3.cact` have the embedding head? | `ModelInfo.HasEmbeddingHead` is read from header (`Model.cs:358`); `NeedleSession` checks `model.Info.HasEmbeddingHead` before enabling retrieval. | Check `model.Info.HasEmbeddingHead` at startup; fall back cleanly to `RetrievalTopK = GrammarToolCount` when false. |
| **N7** | Which languages do `Needle 3` and `Whistle` handle well? | `Whistle` reads supported language tags directly from the `.cact` tokenizer (`Whistle.Languages`, `Whistle.cs:82`); `VoiceHostOptions.Language` passes `"en"` or `null` (auto-detect). | Pin English (`"en"`) + domain keyword bias for game commands; read `Whistle.Languages` at boot for validation. |
| **N8** | Is there a way to drive the decoder with test logits? | `NeedleChannel` / `NeedleSession` exposes the lock-free ring seam directly without model inference. | Test deterministic translation & fuzzing via direct `SaySink` / `NeedleChannel` injection; run separate smoke test when `needle3.cact` is present. |
| **N9** | Confidence per call or per reply? | Per reply (`ChannelReply.Reply.Confidence`, `HeadConfidence`, `DecodeConfidence`). `Fixed.ConfidenceToBasisPoints(float)` maps `[0..1]` -> `[0..10000]`. | Gate `BondLoop.Admit` using reply confidence converted via `Fixed.ConfidenceToBasisPoints`. |

### `tl` and `Gi` (`T1`–`T2`, `G1`)

| # | Question | Verified Answer | Contract / Integration Rule |
|---|---|---|---|
| **T1** | Glue call to start/stop a `tl` clip with run-time duration/target, and clip-end event? | In Unity (`com.tl.unity`), `TlRequests.Start`/`Stop`/`Pause`/`Resume`/`Seek`/`Reverse`/`SetSpeed` enqueue `TimelineRequest` onto an entity's `DynamicBuffer<TimelineRequest>`; `TimelineEvent<T>` / `PlaybackFlags.Ended` emit completion/event records. In `.NET` (`Tl.Core`), `TimelineWorld.Start`/`Stop`/`Advance` drive playbacks and outbox sinks. | Hostop `64..68` map to `tl` `Start`/`Stop`/`Pause`/`Resume`/`Seek` (or `.NET` `TimelineWorld`); clip starts/ends and events feed `EdgeKind.ClipStart`/`ClipEnd`/`EventEnter` into `BondLoop.Observe`. |
| **T2** | How `tl` outbox records behave under `Resolve()`? | `sv` treats `Origin.Timeline` outbox records identically to logged inputs under `Resolve()`. | When Bond reactors are armed, re-evaluate reactors via game-driven `Rewind` + re-step instead of raw `sv.Resolve()`. |
| **G1** | How `Gi` publishes enter/leave for an area, and request format for `"move to"`? | `Gi.World.Place`/`Move`/`Stamp`/`Process`/`Query`/`QueryRegion` (`gi-unity` / `grid-influence`, 0 B warm alloc, Burst-callable). | Hostops `72..73` map to `Gi.World.Place`/`Move`; threshold transitions (`> 0` vs `== 0`) feed `EdgeKind.AreaEnter`/`AreaLeave` into `BondLoop.Observe`. |

---

## 2. Core Data & Invariants

1. **Sizes (blittable, `Pack = 4`)**: `BondOp = 40 B`, `BondCommand = 32 B`, `Edge = 12 B`, `Cond = 16 B`, `Effect = 16 B`, `Grant = 40 B`, `HotArm = 48 B`.
2. **Host-visible canonical order**: `Apply` runs (a) grants expiring at `frame` sorted by `Grant.Id`, (b) input commands sorted by `(Issuer, Seq, Sub)`, (c) derived reactor ops from `frame - 1` sorted by `(Issuer, Seq, Sub)`.
3. **22-bit `sv` Source Reservation**: Bond `StatOp` grants map `uint grantId` (`1..0x1FFFFE`) to `(int)(0x200000u | (grantId & 0x1FFFFFu))`, never overlapping game slot sources (`0..0x1FFFFF`) or `EffectKey.NoSource` (`0x3FFFFF`).
4. **0 B Warm Allocation & Parity**: Hot paths (`Admit`, `Apply`, `Observe`, `Rewind`, `Confirm`, `Close`, `ChunkMask`, `RuleText`, `Loops`) allocate `0 B` on managed heaps and produce bit-identical `StateHash`, `FrameHash`, `Journal`, and `ChunkMask` outputs across `net10.0` (AVX-512 / AVX2), `netstandard2.1` (Burst), and `BOND_PORTABLE=true`.
5. **No `InternalsVisibleTo` across Unity Burst boundaries**: All host/Bridge seams between `com.bond.unity`, `com.sv.unity.v4`, and `com.tl.unity` use public blittable types/methods to avoid `BurstDiscardAttribute` / `CS0433` compiler diagnostics.
