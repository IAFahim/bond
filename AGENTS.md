# bond: agent guide

## Start here (mandatory)

1. `git -C <clone of IAFahim/unity-cli-skill> pull --ff-only`, then read `skills/unity-cli-field-notes/SKILL.md` top to bottom. Owner rules 1-23 apply to every change here.
2. Then read this file, `README.md` (the core, its laws and tests) and, for Unity work, `packages/com.bond.unity/README.md`.

Hard rules that bite in this repo:

- Decide, do not ask (15). Own the issues (17): close with a receipt, tick the tracking issue #18.
- Libraries never reference each other (19). `Bond.Core` references neither sv nor Needle; glue lives in `src/Sv.Bond` and in the Unity package.
- Unity systems are `ISystem` (9). A managed library object (an sv world, a Bond driver) is published on a handle entity, as sv's `SvStepSystem` does.
- Never hand-edit Unity-serialized files (8): scenes, assets, metas and ProjectSettings are made by editor scripts.
- Designer values live in assets, not consts (21). State belongs to a world, not a static (23).
- Zero warnings from our code in Unity (22) and in .NET (warnings are errors).
- One Unity process at a time (6).

## What bond is

Bond is the deterministic middle between language and simulation. Needle turns a sentence into a typed command (a guess). Bond checks that command against the pack's verb table, resolves who and where, and lowers it into ops that sv, tl and gi already accept (law). The ops are journaled by frame, so replay, rewind and other machines never run the model.

Bond also holds rules a person says or types at run time ("when HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames"). A rule is checked, read back as exact text, tested on its boundaries, checked for loops, and armed as a reactor that runs on sv's edges.

Who uses it:

- A designer in Unity. They give commands and type rules in the sv playground and watch sv's units react (`packages/com.bond.unity`, *Bond > Build Sv Lego Playground*).
- Needle, for a player's spoken or typed commands. Bond.Gen writes the tool schema from the pack.
- Scripts, tests and other machines, through the same `Admit`.

## How data moves

```
command (verb, who, amount, frames) ──Admit──► verdict: Accepted | NeedsConfirm | Rejected(reason)
                                                 │ accepted or confirmed
                                                 ▼
                                    journal (ops by frame, canonical order)
frame f:  Apply(f, sink) ──► sv records and stat ops ──► sv Step ──► sv events ──► Observe(f, edges, reader)
                                                                                     │ reactors fire
                                                                                     ▼
                                                                         ops for frame f + 1
rewind:   sv.Rewind(epoch); bond.Rewind(frame); replay the frames. Nothing else.
```

Data shapes: a command is a 32-byte `BondCommand`, an op is a 48-byte `BondOp`, an edge a 12-byte `Edge`, a rule is a `ReactorDef` (a trigger edge, a class, up to 4 conditions, up to 4 effects). Everything is unmanaged and allocation-free on warm frames.

## Layers

| Layer | One job | In → out | Law tested alone | Readable dump | Slow reference |
|---|---|---|---|---|---|
| `Journal` | order a frame's ops | ops → ops in (issuer, seq, sub) order | order never depends on arrival | replay log visitor | sorted list |
| `Ledger` | everything that can be taken back | grants → open/closed by frame | rewind is exact with no log | grant table | dictionary |
| `NameTable` | spoken names to slots | name hash → slot or "ambiguous" | never guesses | names list | dictionary |
| `ChunkMask` | sets of units, a word per sv chunk | slots → masks | expands in slot order | bit rows | list of slots |
| `Reactors` | when/if/then on edges | edges + state → ops | exact integer conditions and held grant ownership | rule text | BigInteger |
| `RuleDraft`, `RuleForm` | a rule from clauses, canonical | clauses → `ReactorDef`, hash | same rule, same bytes | `RuleText` | brute force over a box |
| `RuleText`, `RuleWords` | a rule as text, both ways | `ReactorDef` ↔ string | `Parse(Write(d)) == Canonical(d)` | the text itself | n/a (it is the dump) |
| `Loops`, `RuleChecks` | loops and boundary cases | rules + cause list → report | agrees with Floyd-Warshall and the matcher | the report | Floyd-Warshall |
| `BondLoop` | Admit, Confirm, Apply, Observe, Rewind | commands + edges → ops | P1, P3, P4, P6, P10 (README section 4) | `StateHash`, trace | `MiniSv` replay |
| `Bond.Gen` | tables and schemas from a pack | pack JSON → C# and tool schema | rows, text and tool calls give one hash | generated files | `BondRuleRows.Write` |
| `Sv.Bond` | glue to sv, tl, gi, sa, py (.NET; the Gi, SA and py bridges are also synced into the Unity package) | ops → sv records; sv events → edges | rewind and replay bit-exact across libraries | digests | n/a |
| `Bond.Elements` | fire, water, wind, charge and cold across sv v4, Gi and py (netstandard2.1 and .NET 10) | materials + scene + bond verbs → sv lanes, Gi stamps and a spreading heat layer, py modes and updrafts | rewind and replay exact; 0 B warm frames | `ElementsSession.Digest()` | `tests/Bond.Elements.Tests` |
| `Bond.Bind` | move one library's columns into another's each frame (sv lanes, tl spans, Gi fields into physics) | lane, flag and add rows + member bits → target columns or struct fields, dirty and changed bits | every row equals its per-body loop bit for bit, vector or scalar, in table order | `BindTable.Describe()` | the per-body loops in `tests/Bond.Bind.Tests` |
| `com.bond.unity` | the same in Unity (Entities, Burst, HUD) | as above, in ECS order around `SvStepSystem` | EditMode/PlayMode tests | HUD trace | the .NET run |

## Gates

```bash
bash eng/bond-verify.sh               # core: netstandard2.1 + net10.0, every test
bash eng/bond-verify.sh integration   # also the tests against sv, tl, gi, sa, needle-cs pinned in eng/siblings.lock
bash tools/sync-unity.sh --check      # the Unity package's copies of src/ match
```

CI runs these on every pull request and on main: `.github/workflows/bond-dotnet.yml` runs the sync check and the core gate on Linux x64, Linux arm64, macOS and Windows, and the integration gate with each sibling checked out next to bond at its `eng/siblings.lock` commit, then checks that `eng/gen-unity-lego.sh` leaves the generated Unity Lego code unchanged. `.github/workflows/bond-unity.yml` runs the Unity suites on the self-hosted Linux and Windows runners on every push.

`dotnet test tests/Bond.Tests -c Release` and `dotnet test tests/Bond.Bind.Tests -c Release` run the same console runners (they are not xUnit projects) and fail when a check fails; `bond-verify.sh` also covers the portable build.

`eng/siblings.lock` lists each sibling as name, remote and commit. Each checkout sits next to this repo (`../sv`, `../tl`, ...); the integration run fails when one is missing, dirty or not at its pinned commit, unless `BOND_SIBLINGS=any`. After a green run against newer commits, re-pin with `bash eng/bond-verify.sh pin`.

Unity: `unity/BondPlayground` is the project to open and to test from (see `packages/com.bond.unity/README.md`). Run EditMode and PlayMode with the field notes' `unity-batch.sh`, read the XML counts and grep the log for `error CS` and own-code warnings.

After changing `packs/lego` or the sv Lego pack, run `bash eng/gen-unity-lego.sh` and commit the output (it also needs `../needle-cs` for Needle's generator).

Needle in Unity is opt-in. `bash eng/needle-unity.sh bridge` installs the local source package without models. Run `python eng/unity-gate.py test --needle` for the recorded bridge or `test --words` with the staged models and clips (see the package README). BondPlayground lists only `com.bond.unity` in `testables`. Installing Needle enables Bond's Needle suites. Needle's own bench tests require separate test discovery. Keep the local manifest out of commits and use `bash eng/needle-unity.sh remove` to remove the dependency.

## Where things are

- `src/Bond.Core`, `src/Bond.Author`: the core and the authoring checks. Shared files mirrored into the Unity package by `tools/sync-unity.sh`; never edit the copies.
- `src/Bond.Gen`: the generator (verb table, rule rows, Needle tool schema, Unity Lego code).
- `src/Sv.Bond`: .NET glue to the sibling libraries.
- `src/Bond.Elements`: the elements loop over sv v4, Gi and py; its data in `packs/elements`, guide in `docs/ELEMENTS.md`, sample in `samples/Elements`, tests in `tests/Bond.Elements.Tests`. Sync the shared loop and JSON into the package with `bash tools/sync-unity.sh sync`. Its stage and settings are in `Bond.Unity.Elements`, builder and inspector in `Bond.Unity.Elements.Editor`, and PlayMode coverage in `Bond.Unity.Elements.Tests.PlayMode`.
- `src/Bond.Bind`: the binding table (references nothing; see `docs/BOND-BIND.md`). Tests in `tests/Bond.Bind.Tests`, run by `eng/bond-verify.sh`; benchmark in `tools/Bond.Bind.Perf`.
- `packs/lego`: the Lego pack's Bond config (`speak`, `words`, `rules`).
- `packages/com.bond.unity`: the Unity package.
- `unity/BondPlayground`: the Unity project.
- `tests/Bond.Tests`: the core tests. `tests/Bond.Integration.Tests`: against the siblings.
