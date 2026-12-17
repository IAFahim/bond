# Bond Ecosystem Integration Guide

Bond is structured as a zero-allocation, deterministic control & rule-authoring hub (`OpKind 0..255`) designed to connect cleanly with every repository in the ecosystem without coupling `Bond.Core` to any host engine.

---

## 1. Host-Op Port Registry (`OpKind 64..255`)

`Bond.Core.BondPorts` defines standardized `OpKind` ranges for external simulation subsystems. `SvBondSink` / `IHostOpHandler` routes `OpKind < 64` to Bond/sv core and `OpKind >= 64` to pluggable host adapters with zero virtual dispatch:

| Range | Subsystem | Ops / Purpose | Observed Edge Kind |
|---|---|---|---|
| `0..63` | Bond Core & `sv` | `Send`, `StatAdd` (22-bit `SourceId = 0x200000 \| grant`), `StatRemoveSource`, `GrantOpen`, `GrantClose`, `HostFirst` | `EventEnter`, `EventLeave`, `Input` |
| `64..71` | `tl` / `tl.unity` | `TlStart (64)`, `TlStop (65)`, `TlPause (66)`, `TlResume (67)`, `TlSeek (68)`, `TlReverse (69)`, `TlSetSpeed (70)`, `TlReset (71)` | `ClipStart`, `ClipEnd`, `EventEnter` |
| `72..79` | `Gi` (`grid-influence` / `gi-unity`) | `GiPlace (72)`, `GiMove (73)`, `GiRemove (74)`, `GiStamp (75)`, `GiSetGain (76)` | `AreaEnter`, `AreaLeave` |
| `80..87` | `SA` (`sa-motion` / `com.sa.unity`) | `SaPlayClip (80)`, `SaTransition (81)`, `SaStop (82)`, `SaSetSpeed (83)` | `ClipStart`, `ClipEnd`, `EventEnter` |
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
- **py bridge (.NET)**: `PyHostBridge` and `PyBridgeState` (`src/Sv.Bond/PyBondBridge.cs`) drive a py `World` through ports 104..119. A slot is bound to a body with `BindSlot`. `PyImpulse` adds `Amount / 1000` N·s along axis `A` (0 x, 1 y, 2 z) to the body's linear velocity, divided by its mass. `PySetEnable` with `Amount` 0 clears the body's filter and remembers it; 1, or the undo of a held disable, puts it back. `PySetLayer` sets or clears `BelongsTo` bit `A`, and the undo reverses it. `PyTeleport` moves a body to anchor `A` (`SetAnchor`) and stops it; a static body moves with `SetStaticPose`. `PySetTimeScale` stores `Amount` per mille for the host's step. Joint ports are counted in `IgnoredOps`, because py has no joints yet. Triggers registered with `AddTrigger` raise `TriggerEnter` and `TriggerLeave` edges when a bound body's box overlaps the trigger's box and their filters allow it; a disabled body leaves. With no triggers, `Step` returns at once. Snapshots copy bodies, motions and the bridge's own state, and refuse a rewind after a body was added or removed. This box overlap stands in until py's step reports contact events; `ContactEnter` and `ContactLeave` come from those. Measured on this container: 65,536 slots against 16 triggers step in 2.5 ms, and a 262,144-body snapshot takes 8 ms. `PyBridgeTests` checks every port, a 400-frame random run against a slow reference, bit-exact rewind and 0 B warm allocation.

---

## 3. P2P Wire Seam (`BondWire` for `Pinhole.Net`)

`Bond.Core.BondWire` serializes and deserializes frames (`WriteFrame` / `ReadFrame` into caller-owned `Span<byte>` with `PackHash`, `Frame`, `OpCount`, `BondOp[]`, `FrameHash`, `StateHash`) with **0 B allocation**. Remote machines ingest frames via `BondLoop.AddRemote(BondOp*, int)` in any arrival order. `AddRemote` only stores the command; it returns `JournalAdd.OkLate` when the frame already ran, and the caller rewinds and re-steps. `BondSession.ImportFramePacket` (`src/Sv.Bond/BondSession.cs`) does that, and `OutOfOrderWirePacketsRewindAndConvergeBitIdenticallyWithZeroWarmAlloc` tests it.

---

## 4. `IAFahim/GC` Collection Config (`.gc.json`)

Repository root `.gc.json` is preconfigured for `gc` (`src/`, `packages/com.bond.unity/`, `docs/`, `eng/`, `tests/`, excluding `baseline/`, `baseline-bin/`, `bin/`, `obj/`, and binaries). Run `gc` in the repository root to snapshot the repository cleanly.
