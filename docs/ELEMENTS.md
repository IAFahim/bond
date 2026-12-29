# Elements designer guide

Run the field from the bond root with the sibling checkouts in `eng/siblings.lock`.

```bash
dotnet run --project samples/Elements -c Release -- packs/elements 900 60
```

The last two arguments set the frame count and print interval. At frame 120 the east and far crates burn while the closer upwind crate stays dark. By 120 the fire has also thawed the frosty crate, which dries and catches fire by 480. At 420 all six fence posts, all 50 pond tiles and 8 wet shore tiles carry charge. At 600 all 152 dry grass tiles have burned out, the 8 wet shore tiles survive and the soaked crate is still wet. The stock pack gives digest `8fc2ff71579cbd77` at 600 and `675ef83e70ad877c` at 900. The sample checks each of the last 60 frames on replay, or fewer for a short run or a smaller history.

## Tune the pack

Edit the four files in [packs/elements](../packs/elements). Try setting the heat radius to zero. The torch still burns, but it cannot light the field.

| File | Controls |
|---|---|
| `materials.json` | Each row becomes an sv template. Set `burns`, `igniteAt` (heat), `fuel` (burning frames), `flameHeat` (self heat and emitted gain), `health`, and `heatRate` (heat per sensed point of heat or cold per frame). |
| `materials.json` | Set `heat` and `wet` at spawn. A material with `freezes` freezes when wet at or below `freezeAt`, and melts at `thawAt`. Frozen ice emits `coldAura`. Water emits `wetAura`. Gains range from 0 to 16. |
| `materials.json` | Set `conducts` to 1 for permanent conductors such as metal. Set `conductsWhenWet` to true for water. Other wet things receive nearby shocks without relaying them. |
| `glue.json` | Each of `heatStamp`, `coldStamp`, `wetStamp`, `shockStamp` has a `radius` in Gi world units (0 disables it), a peak `value` per gain and a divisor `per`. Divide radius by `giUnitsPerMeter` for metres. |
| `glue.json` | `heatSpread` turns heat into a Gi spreading layer. Each frame every cell sends `share` of its heat to each of its `neighbours` (4 or 8), loses `decay`, and the wind moves `windPerMps` per m/s of the wind at the grid centre one cell downwind. Cells whose wet field reaches `wetBlocks` hold no heat, so fire stops at water. `share` times `neighbours` plus wind and `decay` must stay at or below 1. Remove the block to fall back to cones that lean downwind by `downwindSeconds`. |
| `glue.json` | `conductReach` joins conductive centres within this distance in metres. A connected group shares the strongest active strike. Moving or drying can break a connection. `chargePerShockGain` scales the shock field. |
| `glue.json` | Set `updraftSpeed` in m/s, `updraftHeight` and `updraftHalfWidth` in metres, and `updraftDrag` for how strongly fire lifts bodies. Tune `frozenFriction` and `charredFriction` for ice and ash. |
| `elements.sv.json` | The matter, burning and struck cards control cooling, drying, burn damage and strike strength. Rules control lane bounds and event thresholds. A splash douses fire and preserves unused fuel. |
| `scene.json` | Place individual `things` or rectangular `fields` in metres. Names must be unique. Fields expand to `name.x.z`. The grid covers a square from (x,z) with `2^power` cells per side. Set wind, water and gravity here. |
| `scene.json` | Script frames start at 0. Target a thing by name. The stock verbs are `light` (heat), `splash` (wetness) and `strike` (duration in frames). The verb table and limits live in `glue.json`. |

## Host and rewind

Use `using var session = ElementsFiles.Open("packs/elements")` on .NET. Each `Tick()` runs one fixed step. Keep the input data unchanged during a session.

| Owner | What happens each frame |
|---|---|
| bond | Capture the frame, admit scripted commands once, apply journaled sends, then observe sorted events at the end. |
| Gi | Sense the previous heat, cold, wet and shock fields at py positions, excluding each body's own cold, wet and shock stamp. The heat field carries its history: each `Process` spreads it, lets the wind carry it, decays it and adds the current flames. Things are sensed at cell centres: the grid starts half a cell before `grid.x` and `grid.z`. Publish updated emitters for the next frame. |
| sv v4 | Fold the inputs into lanes, run the cards and report event transitions. |
| py | A body's world bounds overlapping water below its surface feed the wetness rule. Events change modes and materials. Apply water, wind and updrafts, then step the bodies. |

`historyFrames` in `glue.json` sets the rewind window from 0 (off) to 96. Check `CanRewind(frame)` before `Rewind(frame)` or `RewindAndReplay(frame)`. Rewind restores sv history, py and Gi snapshots, and the wind and emitter state. Read the Gi handle again after rewinding. Serialize session creation, rewind and disposal because they create or free Gi worlds.

A game without Elements can omit the assembly entirely. An empty session advances only bond. With history on, native snapshot buffers grow to accommodate larger images and are reused. The benchmark measures managed allocation after warm-up and checks that the fire spread.

```bash
dotnet test tests/Bond.Elements.Tests -c Release
bash eng/bond-verify.sh integration
bash eng/bond-verify.sh bench
```

## Unity playground

In a URP project with `com.bond.unity`, `com.sv.columns`, `com.gi.entities` and `com.iafahim.py`, choose **Bond > Elements > Build Elements Playground**. The builder creates `Assets/BondElements/ElementsPlayground.unity`. Choosing it again opens the saved scene. Existing settings assets are preserved.

| Edit in Assets/BondElements | Effect |
|---|---|
| **ElementsMaterials** | Material rows, original tint and the same burn, freeze and conduction settings as the pack |
| **ElementsWorld** | Grid, ground, gravity, wind, water and script. Select **Elements Stage** to see the volume outlines and any setup warnings. |
| **ElementsTuning** | Stamp reach, heat spread and wind drift, updraft, friction, conduction range, history and verb limits |
| **ElementsPresentation** | Body tints, wet shade, flicker period and overlay colours, height and intensity |
| **Elements Stage** children in the scene | Move and scale the boxes. The Scene ID connects a thing to the script and survives a GameObject rename. Keep IDs unique. |

Press Play for one simulation step per fixed update. Look for orange fire spreading east, darker wet bodies, blue ice, a flickering fence and the red and blue overlay. Stop before editing the setup. For a quick wiring check, set **ElementsTuning > Heat Stamp > Radius** to 0 and play again. Restore it to 2 for the stock scene.

The package seeds new assets from its copy of the pack and `Bond.Unity.Elements/appearance.json`. After a source pack change, run `bash eng/unity-sync.sh sync` in bond. The scene references the sv law directly. Changes to the other seed files apply when creating new assets.
