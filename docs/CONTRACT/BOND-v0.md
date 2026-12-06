# Bond v0 Normative Contract (Checked Against `sv`, `needle-cs`, `tl`, `tl.unity`, `grid-influence`)

An earlier agent wrote this table and said every row was verified. On 2026-11-22 each row was checked by reading the code at these commits (issue #3):

| repo | commit |
|---|---|
| `sv` | `eff683362fd93dcc86060091c3c493ac66c67d65` |
| `needle-cs` | `22ce9f3c8aad650d953fe2049e401fd78651d6ea` |
| `tl` | `8869f979838ff8e24050010d5c1326cf608025af` |
| `tl.unity` | `cc7e7867474b39efa4aa54442db640f059027340` |
| `grid-influence` | `60014c15fd3766b9dfd725d405e19b7fb5f9ed3b` |
| `bond` (sizes and invariants in section 2) | the commit that carries this note |

Rows that were wrong are corrected below and marked **(corrected)**: S10, N1, N2, N6, T1, and invariants 1 and 3. The other rows held, sometimes with a line number fixed.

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
| **S10** | Width and free range of `stat-op` source IDs? | **(corrected)** Two different fields. A record's source in `EffectKey` is 22 bits (`SlotBits = 22`, `SlotMask = NoSource = 0x3FFFFF`, `sv/src/Sv.Core/Effect.cs:56-58`). A stat modifier's `StatOp.Source` is a full `int`: sv only compares it in `RemoveSource` and mixes it into the state hash, and every source sv makes itself is a slot or an id, never negative. | Bond grant ids are `issuer << 23 \| counter` (below 2^31). `SvBondSource.FromGrant` sets bit 31, so a Bond source is negative, one-to-one with the grant id, and never equal to a source sv made. Bond never puts a grant id into an `EffectKey`. The old rule (bit 21 of a 22-bit source, 21-bit grant ids) truncated real grant ids and was replaced. |
| **S11** | Does a `sv` slot have a generation the host can read? | **No.** `ChunkMeta` tracks `Template`, `Live`, `Dying` 64-bit masks and `DeathEpochOf`, not per-slot generations. | Bond keeps grant birth frames (`Grant.Born`) and handles `Kill` notifications before slot reuse. |
| **S12** | Does `PackReader` ignore extra files in the pack folder? | **Yes.** `PackEmitter.ReadFolder` (`sv/src/Sv.Rules/Emit/PackEmitter.cs`) reads only `values.sv.json`, `rules.sv.json`, `cards.sv.json`, `templates.sv.json`. | Keep `speak.bond.json` and `words.bond.json` cleanly in the same pack folder. |
| **S13** | Can `Sv.Rules` run inside a dev player? | **Yes** (`net10.0;netstandard2.1`, zero IDE deps), but C#/Burst compilation of emitted `.g.cs` requires Editor/Roslyn. | `Sv.Rules` can inspect/validate JSON in dev builds; live tier-3 C# bake is Editor-only, while Bond tier-2 rules run everywhere including shipped players. |

### `Needle` (`N1`–`N9`)

| # | Question | Verified Answer | Contract / Integration Rule |
|---|---|---|---|
| **N1** | Layout and size of generated command union; how many fit in the `1,024`-byte reply? | **(corrected)** It is not a union. `Emitter.EmitCommandStruct` (`src/Needle.Generators/Emitter.cs:71`) writes a plain struct: `Kind`, `uint Presence`, then one `<Tool>Args` field for every tool, so its size grows with the tool count. The 1,024 bytes (`NeedleChannel.CallsCapacity`, `src/Needle/Hosting/NeedleChannel.cs:18`) hold the reply's calls as UTF-8 JSON text, not command structs. | How many calls fit depends on the JSON length: a call like `{"name":"hit","arguments":{"who":"my_target","damage":35}}` is about 60 bytes, so about 16 fit. Bond's own `BondCommand` is a separate 32-byte struct that the generated handlers fill. |
| **N2** | Does typed path work with top-K shortlist (`RetrievalTopK`)? | **(corrected)** Yes. `NeedleSession` turns retrieval on when `tools.Count > RetrievalTopK && model.Confidence != null` (`src/Needle/NeedleSession.cs:244`). `RetrievalTopK` defaults to **5** (`NeedleSession.cs:23`), so any tool set with more than 5 tools is shortlisted unless the host raises it. | Measured on the Lego pack (bond #11): a shortlist of 5 out of 11 player tools drops most right verbs. A host sets `RetrievalTopK` to at least the player tool count (the generated `ToolCount`). |
| **N3** | Can one host serve several tool sets on one model and one thread? | `NeedleHost` binds one `ToolsJson` / `NeedleSession` (`NeedleHost.cs:82`). | One `NeedleHost` per active tool family, or share one loaded `Model` across families / use one flat router + family union. |
| **N4** | Are several calls in one reply kept in order? | **Yes.** `CallsUtf8` / `FunctionCalls` preserves emitted call order and `EmitDispatch` calls handlers sequentially. | Spoken rules emit `WHEN`, `IF`, `THEN`, `FOR/HOLD` clauses sequentially onto one `RuleDraft`. |
| **N5** | How big can an enum be before prompt exceeds `MaxPositions` (`2048`)? | `NeedleSession` checks `contextCapacity = Math.Min(options.Context, model.Geometry.MaxSeq)` (`2048`). | Keep grammar enums small (`<= 16`–`32` literals); route open unit/event/area names through `NameTable` (`Hash64.Name`). |
| **N6** | Does `needle3.cact` have the embedding head? | **(corrected)** `ModelInfo.HasEmbeddingHead` exists (`src/Needle/ModelInfo.cs:29`), but `NeedleSession` does not read it. Retrieval depends on the confidence head (`model.Confidence != null`, `NeedleSession.cs:244`) and embeds tools with it. | Do not gate on `HasEmbeddingHead`. Set `RetrievalTopK` to the tool count when no shortlist is wanted. |
| **N7** | Which languages do `Needle 3` and `Whistle` handle well? | `Whistle` reads supported language tags from the `.cact` file (`Whistle.Languages`, `src/Needle/Whistle.cs:56`, filled by `ReadLanguages` at line 82); `VoiceHostOptions.Language` (`src/Needle/Hosting/VoiceHost.cs:15`) passes a tag or `null` (auto-detect). | Pin English (`"en"`) + domain keyword bias for game commands; read `Whistle.Languages` at boot for validation. |
| **N8** | Is there a way to drive the decoder with test logits? | `NeedleChannel` / `NeedleSession` exposes the lock-free ring seam directly without model inference. | Test deterministic translation & fuzzing via direct `SaySink` / `NeedleChannel` injection; run separate smoke test when `needle3.cact` is present. |
| **N9** | Confidence per call or per reply? | Per reply (`ChannelReply.Reply.Confidence`, `HeadConfidence`, `DecodeConfidence`). `Fixed.ConfidenceToBasisPoints(float)` maps `[0..1]` -> `[0..10000]`. | Gate `BondLoop.Admit` using reply confidence converted via `Fixed.ConfidenceToBasisPoints`. |

### `tl` and `Gi` (`T1`–`T2`, `G1`)

| # | Question | Verified Answer | Contract / Integration Rule |
|---|---|---|---|
| **T1** | Glue call to start/stop a `tl` clip with run-time duration/target, and clip-end event? | In Unity (`com.tl.unity`), `TlRequests.Start`/`Stop`/`Pause`/`Resume`/`Seek`/`Reverse`/`SetSpeed` enqueue `TimelineRequest` onto an entity's `DynamicBuffer<TimelineRequest>`; `TimelineEvent<T>` / `PlaybackFlags.Ended` emit completion/event records. **(corrected)** In .NET (`Tl.Core`), `Start` and `Stop` are requests (`Requests.Start`/`Stop`, `tl/src/Tl.Core/Requests.cs:230-231`, and the per-entity form in `PlaybackModel.cs:446-447`); `TimelineWorld.Advance(PlaybackTable, ...)` (`TimelineWorld.Systems.cs:61`) moves the playbacks. | Host ops `64..71` (`BondPorts.TlStart`..`TlReset`) map to tl requests; `src/Sv.Bond/TlBondBridge.cs` does this in .NET with `TimelineWorld` and `PlaybackTable`. No Unity bridge exists yet (#1); clip starts/ends and events feed `EdgeKind.ClipStart`/`ClipEnd`/`EventEnter` into `BondLoop.Observe`. |
| **T2** | How `tl` outbox records behave under `Resolve()`? | `sv` treats `Origin.Timeline` outbox records identically to logged inputs under `Resolve()`. | When Bond reactors are armed, re-evaluate reactors via game-driven `Rewind` + re-step instead of raw `sv.Resolve()`. |
| **G1** | How `Gi` publishes enter/leave for an area, and request format for `"move to"`? | `Gi.World.Place`/`Move`/`Stamp`/`Process`/`Query`/`QueryRegion` (`gi-unity` / `grid-influence`, 0 B warm alloc, Burst-callable). | Hostops `72..73` map to `Gi.World.Place`/`Move`; threshold transitions (`> 0` vs `== 0`) feed `EdgeKind.AreaEnter`/`AreaLeave` into `BondLoop.Observe`. |

---

## 2. Core Data & Invariants

1. **Sizes (blittable)** **(corrected)**: `BondOp = 48 B`, `BondCommand = 32 B`, `Edge = 12 B`, `Cond = 16 B`, `Effect = 16 B` (all five pinned in `AloneTests.cs`), `HotArm = 48 B` (`Size = 48`). `Grant` is 64 B with held ownership, the first held-once frame and three internal links.
2. **Host-visible canonical order**: `Apply` runs (a) grants expiring at `frame` sorted by `Grant.Id`, (b) input commands sorted by `(Issuer, Seq, Sub)`, (c) derived reactor ops from `frame - 1` sorted by `(Issuer, Seq, Sub)`.
3. **sv stat source for a grant** **(corrected)**: `SvBondSource.FromGrant(grantId) = (int)(0x80000000u | grantId)` for `grantId` in `1..0x7FFFFFFF` (Bond ids are `issuer << 23 | counter`). The source is negative, so it never equals a slot or id that sv uses itself. See S10.
4. **0 B Warm Allocation & Parity**: Hot paths (`Admit`, `Apply`, `Observe`, `Rewind`, `Confirm`, `Close`, `ChunkMask`, `RuleText`, `Loops`) allocate `0 B` on managed heaps and produce bit-identical `StateHash`, `FrameHash`, `Journal`, and `ChunkMask` outputs across `net10.0` (AVX-512 / AVX2), `netstandard2.1` (Burst), and `BOND_PORTABLE=true`.
5. **No `InternalsVisibleTo` across Unity Burst boundaries** (a rule for #1, not yet exercised): `com.bond.unity` does not reference `com.sv.unity.v4` or `com.tl.unity` today. When it does, the seams use public blittable types and methods, which avoids `BurstDiscardAttribute` / `CS0433` diagnostics.

6. **Wire frames.** Header version 1 uses the 32-bit field at byte offset 12 and carries 48-byte `BondOp` values. Legacy packets return `UnsupportedVersion`. A close carries its resolved weight in `B`.
