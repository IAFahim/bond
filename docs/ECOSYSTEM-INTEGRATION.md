# Bond Ecosystem Integration Guide

Bond is structured as a zero-allocation, deterministic control & rule-authoring hub (`OpKind 0..255`) designed to connect cleanly with every repository in the ecosystem without coupling `Bond.Core` to any host engine.

---

## 1. Host-Op Port Registry (`OpKind 64..255`)

`Bond.Core.BondPorts` defines standardized `OpKind` ranges for external simulation subsystems. `SvBondSink` / `IHostOpHandler` routes `OpKind < 64` to Bond/sv core and `OpKind >= 64` to pluggable host adapters with zero virtual dispatch:

| Range | Subsystem | Ops / Purpose | Observed Edge Kind |
|---|---|---|---|
| `0..63` | Bond Core & `sv` | `Send`, `StatAdd` (22-bit `SourceId = 0x200000 \| grant`), `StatRemoveSource`, `GrantOpen`, `GrantClose`, `HostFirst` | `EventEnter`, `EventLeave`, `Input` |
| `64..71` | `tl` / `com.tl.unity` | `TlStart (64)`, `TlStop (65)`, `TlPause (66)`, `TlResume (67)`, `TlSeek (68)`, `TlReverse (69)`, `TlSetSpeed (70)`, `TlReset (71)` | `ClipStart`, `ClipEnd`, `EventEnter` |
| `72..79` | `Gi` (`grid-influence` / `com.gi.entities`) | `GiPlace (72)`, `GiMove (73)`, `GiRemove (74)`, `GiStamp (75)`, `GiSetGain (76)` | `AreaEnter`, `AreaLeave` |
| `80..87` | `SA` (`sa` / `com.sa.unity`) | `SaPlayClip (80)`, `SaTransition (81)`, `SaStop (82)`, `SaSetSpeed (83)` | `ClipStart`, `ClipEnd`, `EventEnter` |
| `88..95` | `ecs-kernels` | `KernelSetParam (88)`, `KernelTrigger (89)` | `EventEnter` |
| `96..103` | Transport (`BondWire` / `Pinhole.Net`) | Lockstep frame / snapshot / rewind sync control | — |
| `104..119` | `py` physics | `PyImpulse (104)`, `PySetEnable (105)`, `PySetLayer (106)`, `PyJointOpen (107)`, `PyJointClose (108)`, `PySetTimeScale (109)`, `PyTeleport (110)` | `ContactEnter`, `ContactLeave`, `TriggerEnter`, `TriggerLeave` |
| `120..127` | Reserved | — | — |
| `128..255` | Open extension | Custom game verbs (`HostOp` / `HostGrant`) | Any `EdgeKind` |

---

## 2. Staying Ready for Incoming `tl` & `tl.unity` Commits (`#669`, `perf/662-fused-row`, `#663`)

- **Public host seams only**: `TlBondBridge` (`src/Sv.Bond`, .NET) uses only public `Tl` types: `TimelineWorld`, `PlaybackTable`, `PlaybackView` and `PlaybackFlags`. Nothing uses `Tl.Unity` yet (#1). When a Unity bridge is written, it goes through `TimelineRequest` / `TlRequests` and `TimelineEvent<T>`, with no `InternalsVisibleTo` across Burst assemblies (that causes `BurstDiscardAttribute` / `CS0433` fallbacks).
- **Zero static mutable state**: multi-world safe for both server/client test worlds and Unity Editor live preview.
- **Bit-exact lockstep clock (.NET)**: `BondSession` (`src/Sv.Bond`) rewinds `BondLoop`, the sv world, tl, gi and sa on the same frame counter; `MultiLibrarySessionRewindAndReplayIsBitExactAcrossSvTlGiSaAndBond` proves it. In Unity, `BondLockstepController` drives only `BondLoop` and its own playground arena; it is not wired to sv, tl.unity or gi-unity yet (issue #1).
- **py bridge (.NET)**: `PyHostBridge` and `PyBridgeState` (`src/Sv.Bond/PyBondBridge.cs`) drive a py `World` through ports 104..119. A slot is bound to a body with `BindSlot`. `Step` runs py's own `World.Step` with bond's delta times `PySetTimeScale` per mille (0 pauses it; set `DrivesWorld = false` when the host steps py itself), then turns py's sorted `World.Events` into edges with `PyEdges.Translate`, walking only py's `World.Transitions` index of Enter and Leave events when fewer than half the events change and scanning every event otherwise: each Enter or Leave between a bound body and a body named with `SetTouch` (a `ContactEnter`/`ContactLeave` edge) or `AddTrigger` (a `TriggerEnter`/`TriggerLeave` edge, which also gives the body py's trigger material) becomes an edge on the bound slot whose id is the other body's name and whose `Other` is the other body's slot. The bridge keeps no overlap state and scans nothing: py's broadphase finds the pairs and py's `Touching` list remembers them, so a step costs O(changes). `PyImpulse` adds `Amount / 1000` N·s along axis `A` (0 x, 1 y, 2 z) over the body's mass. `PySetEnable` sets or clears `Modes.NoCollide` in the body's base mode, so py drops its pairs and raises the Leave edges. `PySetLayer` sets or clears `BelongsTo` bit `A` in the base filter. Both call `World.MarkSpansDirty`, and every port that changes a body wakes it first, so a sleeping body reacts. `PyJointOpen` and `PyJointClose` disable or re-enable joint `A` (a close also mends a broken joint). `PyTeleport` moves a body to anchor `A` (`SetAnchor`) and stops it; a static body moves with `SetStaticPose`. Undo reverses each of these. Snapshots are py's own `World.Capture` and `World.Restore` into one native block per frame, sized from `SnapshotSize`, plus the bridge's time scale; a rewind also brings back bodies removed since. `Workers` passes a worker count to `World.Step` and `World.Restore`. Measured on this container, pinned to one core: `Translate` takes 6.3 ns per event for 1M sorted events with 10% changes, and 17 ns per event when every event changes (33 ns without its prefetch of the other body's link); walking the index for 104,985 changes among those 1M events takes 2.6 ms against 9 ms for the scan; with 65,536 bound crates resting on a named ground and 16 trigger pads, translation takes 1.2 us instead of the 0.3 ms a scan of their 69,888 Stay events costs; py's capture of 4,101 bodies (1.5 MiB) takes 0.12 ms and its restore 0.2 ms (262,149 bodies: 16 ms and 25 ms). A rewind's check uses py's `World.Digest`, so digests are only compared within one py version. In Unity the same file is synced to `packages/com.bond.unity/Bond.Unity.Sv.Py/Glue` (`eng/unity-sync.sh`); there it compiles under C# 9 without the .NET 8 helpers (memory from `PyMemory`, edges added one by one), and `BondSvPyBridge` (`Bond.Unity.Sv.Py`, only with `com.iafahim.py` installed) builds a stage from a `BondPyStageSettings` asset and is attached to the sv Lego playground, whose pack has `launch`, `shove`, `phase`, `slow_time` and `teleport` and the names `touch Ground` and `trigger Pad` (`LegoPyVerbsTests`). `PyBridgeTests` checks every port, edges against a slow linear-scan translation over a 300-frame random run, a rewind and resimulation that equals a straight run bit for bit, and 0 B warm allocation; `tools/Py.Bridge.Perf` measures it.

---

## 3. P2P Wire Seam (`BondWire` for `Pinhole.Net`)

`Bond.Core.BondWire` serializes and deserializes frames (`WriteFrame` / `ReadFrame` into caller-owned `Span<byte>` with `PackHash`, `Frame`, `OpCount`, `BondOp[]`, `FrameHash`, `StateHash`) with **0 B allocation**. Remote machines ingest frames via `BondLoop.AddRemote(BondOp*, int)` in any arrival order. `AddRemote` only stores the command; it returns `JournalAdd.OkLate` when the frame already ran, and the caller rewinds and re-steps. `BondSession.ImportFramePacket` (`src/Sv.Bond/BondSession.cs`) does that, and `OutOfOrderWirePacketsRewindAndConvergeBitIdenticallyWithZeroWarmAlloc` tests it.

---

## 4. `IAFahim/GC` Collection Config (`.gc.json`)

Repository root `.gc.json` is preconfigured for `gc` (`src/`, `packages/com.bond.unity/`, `docs/`, `eng/`, `tests/`, excluding `baseline/`, `baseline-bin/`, `bin/`, `obj/`, and binaries). Run `gc` in the repository root to snapshot the repository cleanly.
